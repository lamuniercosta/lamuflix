import { execFile, execFileSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { createServer } from 'node:net';
import {
  chmodSync,
  existsSync,
  mkdirSync,
  readFileSync,
  readdirSync,
  rmSync,
  statSync,
  writeFileSync,
} from 'node:fs';
import path from 'node:path';
import { promisify } from 'node:util';
import { fileURLToPath } from 'node:url';
import {
  ALL_SEED_MOVIES,
  BASELINE_OUTSIDE_LIBRARY_EVIDENCE,
  DEV571_OUTSIDE_LIBRARY_EVIDENCE,
  DEV575_HLS_FIXTURES,
  DEV589_SMOKE_FIXTURE,
  FOR_YOU_CATALOG_MOVIES,
  generateFixtures,
  MANUAL_MATCH_MOVIES,
  OUTSIDE_LIBRARY_FIXTURE,
  RESERVED_MOVIE,
  SEED_MOVIES,
  SUBTITLE_FIXTURES,
  SUBTITLE_PROVIDER_FIXTURE,
} from './fixtures.mjs';
import { loadDev471Fixture, stageDev471Fixture } from './fixtures/dev471/prepare.mjs';
import {
  STACK_START_ATTEMPTS,
  STACK_START_RETRY_DELAY_MS,
  isTransientStartupFailure,
} from './startupRetry.mjs';

const execFileAsync = promisify(execFile);
const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const webDir = path.resolve(scriptDir, '..');
const repoRoot = path.resolve(webDir, '..');
const runtimeDir = path.join(scriptDir, '.runtime');
const evidenceDir = path.join(runtimeDir, 'evidence');
const libraryDir = path.join(runtimeDir, 'library');
const sampleLibraryDir = path.join(repoRoot, 'docker', 'sample-library');
const baseCompose = path.join(repoRoot, 'docker-compose.yml');
const overlayCompose = path.join(scriptDir, 'compose.e2e.yml');
const stubScript = path.join(scriptDir, 'stub.mjs');
const envFile = path.join(runtimeDir, 'compose.env');
const settingsFile = path.join(runtimeDir, 'api.settings.json');
const responsesFile = path.join(runtimeDir, 'stub.responses.json');
const contextFile = path.join(runtimeDir, 'context.json');
const WAIT_BUDGET_MS = 120_000;
const STACK_START_TIMEOUT_MS = 1_800_000;
const TEARDOWN_TIMEOUT_MS = 180_000;
const STUB_SERVICE = 'omdb-stub';
const DAILY_ALLOWANCE = 100;
const STUB_PORT = 18080;
const STUB_TLS_PORT = 18443;
const BASE_URL = 'http://localhost:3000';
const DOCKER = process.env.DOCKER ?? 'docker';
const TLS_DIR = path.join(runtimeDir, 'tls');
const TLS_CERT_FILE = path.join(TLS_DIR, 'cert.pem');
const TLS_KEY_FILE = path.join(TLS_DIR, 'key.pem');

const DEV471_SPEC = 'dev471-compose-smoke.e2e.ts';
const DEV589_SPEC = 'dev589-marked-title-seed.e2e.ts';
const SMOKE_MODE = process.env.E2E_SMOKE_MODE === 'dev471';
const DEV589_MODE = process.env.E2E_SMOKE_MODE === 'dev589';

const projectName =
  process.env.E2E_PROJECT_NAME ?? `lamuflix-e2e-${randomBytes(4).toString('hex')}`;
const secrets = [];
const streamEvidenceFile = path.join(evidenceDir, 'stream-acceptance.json');
const seekEvidenceFile = path.join(evidenceDir, 'browser-seek.json');
let postgresUser;
let exitCode = 0;

function sleep(milliseconds) {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

function log(message) {
  process.stdout.write(`${message}\n`);
}

function composePath(value) {
  return value.replaceAll('\\', '/');
}

function gitHead() {
  try {
    return execFileSync('git', ['rev-parse', 'HEAD'], { cwd: repoRoot, encoding: 'utf8' }).trim();
  } catch {
    return null;
  }
}

function randomSecret(bytes = 24) {
  return randomBytes(bytes).toString('hex');
}

function rememberSecret(value) {
  secrets.push(value);
  return value;
}

function sanitize(text) {
  let result = String(text ?? '');
  for (const secret of secrets) {
    result = result.split(secret).join('[redacted]');
  }
  return result;
}

function envLine(name, value) {
  return `${name}=${value}`;
}

function credentialPair(name, value) {
  return `${name}=${value}`;
}

function writeComposeEnv(credentials) {
  postgresUser = credentials.postgresUser;
  const lines = [
    envLine('POSTGRES_USER', credentials.postgresUser),
    envLine('POSTGRES_PASSWORD', credentials.postgresPassword),
    envLine('RABBITMQ_USER', credentials.rabbitUser),
    envLine('RABBITMQ_PASSWORD', credentials.rabbitPassword),
    envLine('LIBRARY_PATH', composePath(libraryDir)),
    envLine('E2E_SETTINGS_FILE', composePath(settingsFile)),
    envLine('E2E_STUB_SCRIPT', composePath(stubScript)),
    envLine('E2E_STUB_RESPONSES_FILE', composePath(responsesFile)),
    envLine('E2E_STUB_PORT', String(STUB_PORT)),
    envLine('E2E_STUB_TLS_PORT', String(STUB_TLS_PORT)),
    envLine('E2E_STUB_TLS_CERT_FILE', composePath(TLS_CERT_FILE)),
    envLine('E2E_STUB_TLS_KEY_FILE', composePath(TLS_KEY_FILE)),
    envLine('E2E_STUB_SUBTITLE_API_KEY', credentials.subtitleApiKey),
    envLine('E2E_WAIT_BUDGET_MS', String(WAIT_BUDGET_MS)),
  ];
  writeFileSync(envFile, `${lines.join('\n')}\n`);
}

function providerBaseUrl() {
  return process.env.E2E_OMDB_BASE_URL ?? `http://127.0.0.1:${STUB_PORT}/`;
}

function subtitleProviderBaseUrl() {
  return `https://127.0.0.1:${STUB_TLS_PORT}/`;
}

function validateProviderSettings(settings) {
  if (settings.Features?.LocalPlay !== false) {
    throw new Error('generated settings must set Features.LocalPlay to false');
  }

  const parsed = new URL(settings.Omdb.BaseUrl);
  if (parsed.protocol !== 'http:' || parsed.hostname !== '127.0.0.1') {
    throw new Error('Omdb:BaseUrl must be http on the literal host 127.0.0.1');
  }

  if (settings.Omdb.Quota?.DailyLimit !== DAILY_ALLOWANCE) {
    throw new Error('generated settings must provision a positive Omdb:Quota:DailyLimit');
  }

  if (!String(settings.Thumbnails?.CacheDirectory ?? '').startsWith('/')) {
    throw new Error('generated settings must set an absolute Thumbnails:CacheDirectory');
  }

  const subtitleBaseUrl = settings.Subtitles?.OpenSubtitles?.BaseUrl;
  const parsedSubtitleBaseUrl = new URL(subtitleBaseUrl ?? '');
  if (
    parsedSubtitleBaseUrl.protocol !== 'https:' ||
    parsedSubtitleBaseUrl.hostname !== '127.0.0.1'
  ) {
    throw new Error('Subtitles:OpenSubtitles:BaseUrl must be https on the literal host 127.0.0.1');
  }

  const allowedHosts = settings.Subtitles?.OpenSubtitles?.DownloadAllowedHosts ?? [];
  if (!allowedHosts.includes('127.0.0.1') || !allowedHosts.includes('localhost')) {
    throw new Error(
      'Subtitles:OpenSubtitles:DownloadAllowedHosts must allow the API host 127.0.0.1 and the link host localhost',
    );
  }
  if (settings.Subtitles?.OpenSubtitles?.DownloadLinkHost !== 'localhost') {
    throw new Error('Subtitles:OpenSubtitles:DownloadLinkHost must be the e2e link host localhost');
  }
}

function writeSettings(settings) {
  writeFileSync(settingsFile, `${JSON.stringify(settings, null, 2)}\n`);
}

function buildSettings() {
  const postgresUser = rememberSecret(`lamuflix_${randomSecretsuffix(8)}`);
  const postgresCredential = rememberSecret(randomSecret());
  const rabbitUser = rememberSecret(`lamuflix_${randomSecretsuffix(8)}`);
  const rabbitCredential = rememberSecret(randomSecret());
  const omdbApiKey = rememberSecret(randomSecret(16));
  const subtitleApiKey = rememberSecret(randomSecret(16));

  const settings = {
    Features: { LocalPlay: false },
    Database: { ApplyMigrationsOnStartup: true },
    ConnectionStrings: {
      DefaultConnection: [
        'Host=postgres',
        'Database=lamuflix',
        credentialPair('Username', postgresUser),
        credentialPair('Password', postgresCredential),
      ].join(';'),
    },
    RabbitMq: {
      HostName: 'rabbitmq',
      UserName: rabbitUser,
      Password: rabbitCredential,
      RetryDelay: '00:00:30',
    },
    Omdb: {
      ApiKey: omdbApiKey,
      BaseUrl: providerBaseUrl(),
      Quota: { DailyLimit: DAILY_ALLOWANCE },
    },
    Tmdb: {
      Enabled: true,
      ApiKey: rememberSecret(randomSecret(16)),
      BaseUrl: providerBaseUrl(),
    },
    Ollama: {
      Endpoint: providerBaseUrl(),
      ModelName: 'all-minilm',
    },
    Enrichment: {
      SweepInterval: '00:01:00',
      ClaimLease: '00:00:10',
    },
    Library: {
      RootPath: '/media/library',
    },
    Thumbnails: {
      Enabled: true,
      CacheDirectory: '/tmp/thumbnails',
    },
    Subtitles: {
      SaveEnabled: true,
      PreferredLanguages: [SUBTITLE_PROVIDER_FIXTURE.language],
      OpenSubtitles: {
        ApiKey: subtitleApiKey,
        BaseUrl: subtitleProviderBaseUrl(),
        UserAgent: 'LamuFlix-E2E/DEV-525',
        DownloadAllowedHosts: ['127.0.0.1', 'localhost'],
        DownloadLinkHost: 'localhost',
        MaxDownloadBytes: 1048576,
        RequestTimeout: '00:00:15',
      },
    },
  };

  validateProviderSettings(settings);
  return {
    settings,
    credentials: {
      postgresUser,
      postgresPassword: postgresCredential,
      rabbitUser,
      rabbitPassword: rabbitCredential,
      subtitleApiKey,
    },
  };
}

function randomSecretsuffix(length) {
  return randomBytes(length).toString('hex').slice(0, length);
}

function foundBody(movie) {
  return {
    Response: 'True',
    Title: movie.title,
    Type: 'movie',
    Year: String(movie.year),
    Runtime: `${movie.runtimeMinutes} min`,
    Plot: movie.plot ?? `${movie.title} smoke fixture.`,
    Rated: 'N/A',
    imdbRating: movie.rating,
    imdbID: movie.imdbId,
    Poster: movie.posterUrl ?? 'N/A',
    Genre: movie.genre,
    Director: movie.director ?? 'Smoke Fixture',
    Writer: 'Smoke Fixture',
    Actors: 'Smoke Fixture',
    Metascore: 'N/A',
  };
}

const manualMatchMovies = MANUAL_MATCH_MOVIES.map((movie) => ({
  ...movie,
  posterUrl: `${BASE_URL}/e2e-posters/${movie.imdbId}.svg`,
}));

function writeStubResponses(fixture) {
  const responses = [...ALL_SEED_MOVIES, RESERVED_MOVIE, ...FOR_YOU_CATALOG_MOVIES].map(
    (movie) => ({
      title: movie.title,
      year: movie.year,
      body: foundBody(movie),
    }),
  );
  for (const movie of manualMatchMovies) {
    responses.push({
      title: movie.title,
      year: movie.year,
      manual: true,
      body: foundBody(movie),
    });
  }
  if (fixture) {
    responses.push({
      title: fixture.title,
      year: fixture.year,
      body: {
        Response: 'True',
        Title: fixture.title,
        Type: 'movie',
        Year: String(fixture.year),
        Runtime: `${fixture.runtimeMinutes} min`,
        Plot: fixture.plot,
        Rated: 'N/A',
        imdbRating: fixture.rating,
        imdbID: fixture.imdbId,
        Poster: 'N/A',
        Genre: fixture.genre,
        Director: fixture.director,
        Writer: fixture.director,
        Actors: fixture.director,
        Metascore: 'N/A',
      },
    });
  }
  writeFileSync(
    responsesFile,
    `${JSON.stringify({ responses, subtitleProvider: SUBTITLE_PROVIDER_FIXTURE }, null, 2)}\n`,
  );
}

function writeContext(fixture) {
  const context = {
    project: projectName,
    composeFiles: [composePath(baseCompose), composePath(overlayCompose)],
    envFile: composePath(envFile),
    stubService: STUB_SERVICE,
    stubPort: STUB_PORT,
    waitBudgetMs: WAIT_BUDGET_MS,
    baseURL: BASE_URL,
    seedTitles: SEED_MOVIES.map((movie) => movie.title),
    hlsFixtures: DEV575_HLS_FIXTURES.map((fixture) => ({
      title: fixture.title,
      codec: fixture.codec,
      subtitleText: fixture.subtitleText ?? null,
      relativePath: fixture.relativePath,
    })),
    seedMovies: ALL_SEED_MOVIES.map((movie) => ({
      title: movie.title,
      relativePath: movie.relativePath,
    })),
    forYouCatalog: FOR_YOU_CATALOG_MOVIES.map((movie) => ({
      title: movie.title,
      relativePath: movie.relativePath,
    })),
    outsideLibrary: OUTSIDE_LIBRARY_FIXTURE,
    outsideLibraryEvidence: [BASELINE_OUTSIDE_LIBRARY_EVIDENCE, ...DEV571_OUTSIDE_LIBRARY_EVIDENCE],
    dev589: {
      markedTmdbId: DEV589_SMOKE_FIXTURE.marked.tmdbId,
      markedTitle: DEV589_SMOKE_FIXTURE.marked.title,
      candidateTmdbId: DEV589_SMOKE_FIXTURE.candidate.tmdbId,
      candidateTitle: DEV589_SMOKE_FIXTURE.candidate.title,
      candidateReleaseYear: DEV589_SMOKE_FIXTURE.candidate.releaseYear,
      decoyTmdbId: DEV589_SMOKE_FIXTURE.decoy.tmdbId,
      decoyTitle: DEV589_SMOKE_FIXTURE.decoy.title,
      collectionId: DEV589_SMOKE_FIXTURE.collectionId,
      seedTitle: DEV589_SMOKE_FIXTURE.seedTitle,
      expectedReason: `Recommended for ${DEV589_SMOKE_FIXTURE.marked.title} and ${DEV589_SMOKE_FIXTURE.seedTitle}`,
    },
    manualMatchMovies,
    reservedMovie: { title: RESERVED_MOVIE.title, year: RESERVED_MOVIE.year },
    reservedFolders: { ...RESERVED_MOVIE.folders },
    subtitleProvider: {
      movieTitle: SUBTITLE_PROVIDER_FIXTURE.movieTitle,
      language: SUBTITLE_PROVIDER_FIXTURE.language,
      fileId: SUBTITLE_PROVIDER_FIXTURE.fileId,
      release: SUBTITLE_PROVIDER_FIXTURE.release,
      downloadCount: SUBTITLE_PROVIDER_FIXTURE.downloadCount,
      cueText: SUBTITLE_PROVIDER_FIXTURE.cueText,
      additionalCandidates: SUBTITLE_PROVIDER_FIXTURE.additionalCandidates.map((candidate) => ({
        fileId: candidate.fileId,
        release: candidate.release,
        downloadCount: candidate.downloadCount,
        cueText: candidate.cueText,
      })),
    },
    subtitleFixtures: {
      listed: {
        title: SUBTITLE_FIXTURES.listed.title,
        relativePath: SUBTITLE_FIXTURES.listed.relativePath,
        tracks: SUBTITLE_FIXTURES.listed.tracks.map((track) => ({
          label: track.label,
          language: track.language,
          isDefault: track.isDefault,
          cueText: track.cueText,
        })),
      },
      broken: {
        title: SUBTITLE_FIXTURES.broken.title,
        relativePath: SUBTITLE_FIXTURES.broken.relativePath,
      },
    },
    runtimeDir: composePath(runtimeDir),
  };
  if (fixture) {
    context.dev471Fixture = fixture;
  }
  writeFileSync(contextFile, `${JSON.stringify(context, null, 2)}\n`);
}

function prepare() {
  rmSync(runtimeDir, { recursive: true, force: true });
  mkdirSync(runtimeDir, { recursive: true });

  const { settings, credentials } = buildSettings();
  writeSettings(settings);
  writeComposeEnv(credentials);
  generateCertificates();
  generateFixtures({ sampleLibraryDir, libraryDir });
  allowContainerLibraryWrites(libraryDir);
  const fixture = SMOKE_MODE ? dev471Fixture() : null;
  writeStubResponses(fixture);
  writeContext(fixture);
}

function resolveOpenSsl() {
  const candidates = [];
  if (process.env.OPENSSL) {
    candidates.push(process.env.OPENSSL);
  }
  candidates.push('openssl');
  if (process.platform === 'win32') {
    candidates.push(
      'C:/Program Files/Git/usr/bin/openssl.exe',
      'C:/Program Files/Git/mingw64/bin/openssl.exe',
    );
  }
  for (const candidate of candidates) {
    try {
      execFileSync(candidate, ['version'], { stdio: 'ignore', windowsHide: true });
      return candidate;
    } catch {
      // Candidate unavailable here; try the next one.
    }
  }
  return 'openssl';
}

function generateCertificates() {
  mkdirSync(TLS_DIR, { recursive: true });
  try {
    execFileSync(
      resolveOpenSsl(),
      [
        'req',
        '-x509',
        '-newkey',
        'rsa:2048',
        '-nodes',
        '-sha256',
        '-days',
        '2',
        '-subj',
        '/CN=127.0.0.1',
        '-addext',
        'subjectAltName=IP:127.0.0.1,DNS:localhost',
        '-keyout',
        TLS_KEY_FILE,
        '-out',
        TLS_CERT_FILE,
      ],
      { stdio: 'ignore', windowsHide: true },
    );
  } catch (error) {
    throw new Error(
      'generating the ephemeral E2E subtitle-provider certificate requires the openssl CLI on PATH',
      { cause: error },
    );
  }
}

function allowContainerLibraryWrites(root) {
  const pending = [root];
  while (pending.length > 0) {
    const current = pending.pop();
    for (const entry of readdirSync(current, { withFileTypes: true })) {
      const full = path.join(current, entry.name);
      if (entry.isDirectory()) {
        fsChmod(full, 0o777);
        pending.push(full);
      } else if (entry.isFile()) {
        fsChmod(full, 0o666);
      }
    }
  }
  fsChmod(root, 0o777);
}

function fsChmod(target, mode) {
  try {
    chmodSync(target, mode);
  } catch {
    // Bind mounts that do not carry POSIX modes (Windows hosts) accept writes anyway.
  }
}

function dev471Fixture() {
  const fixture = loadDev471Fixture();
  stageDev471Fixture({ libraryDir, fixture });
  return fixture;
}

function bindFree(port, host) {
  return new Promise((resolve) => {
    const server = createServer();
    server.once('error', (error) => {
      resolve(error.code === 'EAFNOSUPPORT' || error.code === 'EADDRNOTAVAIL');
    });
    server.listen(port, host, () => {
      server.close(() => resolve(true));
    });
  });
}

async function assertPortFree() {
  const hosts = ['127.0.0.1', '0.0.0.0', '::1'];
  for (const host of hosts) {
    if (!(await bindFree(3000, host))) {
      throw new Error(`localhost:3000 is already in use (${host})`);
    }
  }
}

function composeArgs(args) {
  return [
    'compose',
    '-p',
    projectName,
    '-f',
    baseCompose,
    '-f',
    overlayCompose,
    '--env-file',
    envFile,
    ...args,
  ];
}

async function compose(args, { timeout = WAIT_BUDGET_MS, allowFailure = false } = {}) {
  try {
    const result = await execFileAsync(DOCKER, composeArgs(args), {
      cwd: repoRoot,
      env: { ...process.env, LIBRARY_PATH: composePath(libraryDir) },
      timeout,
      maxBuffer: 20 * 1024 * 1024,
      windowsHide: true,
    });
    return { code: 0, stdout: result.stdout ?? '', stderr: result.stderr ?? '' };
  } catch (error) {
    const result = {
      code: typeof error.code === 'number' ? error.code : 1,
      stdout: error.stdout ?? '',
      stderr: error.stderr ?? error.message ?? '',
    };
    if (allowFailure) {
      return result;
    }

    throw new Error(`docker compose ${args[0]} failed: ${sanitize(result.stderr)}`, {
      cause: error,
    });
  }
}

async function stubControl(action, args = [], { allowFailure = false } = {}) {
  const result = await compose(
    ['exec', '-T', STUB_SERVICE, 'node', '/e2e/stub.mjs', 'control', action, ...args],
    { allowFailure: true, timeout: WAIT_BUDGET_MS },
  );

  if (result.code !== 0 && !allowFailure) {
    throw new Error(`stub control ${action} failed: ${sanitize(result.stderr || result.stdout)}`);
  }

  return result;
}

async function waitForStub() {
  const deadline = Date.now() + WAIT_BUDGET_MS;
  while (Date.now() < deadline) {
    const result = await stubControl('health', [], { allowFailure: true });
    if (result.code === 0) {
      return;
    }
    await sleep(500);
  }

  throw new Error('stub readiness did not arrive within the wait budget');
}

async function stubStatus() {
  const result = await stubControl('status');
  return JSON.parse(result.stdout.trim());
}

async function assertNoUnexpectedProviderRequests() {
  const status = await stubStatus();
  if (Array.isArray(status.unexpectedRequests) && status.unexpectedRequests.length > 0) {
    throw new Error(`unexpected provider requests: ${JSON.stringify(status.unexpectedRequests)}`);
  }
}

async function readJson(url, options = {}, timeoutMs = WAIT_BUDGET_MS) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), Math.max(timeoutMs, 1));
  try {
    const response = await fetch(url, { ...options, signal: controller.signal });
    if (!response.ok) {
      throw new Error(`${options?.method ?? 'GET'} ${url} returned ${response.status}`);
    }
    return await response.json();
  } finally {
    clearTimeout(timer);
  }
}

async function seedMovies() {
  for (const movie of ALL_SEED_MOVIES) {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), WAIT_BUDGET_MS);
    try {
      const response = await fetch(`${BASE_URL}/api/movies/import`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ folderPath: movie.relativePath }),
        signal: controller.signal,
      });

      if (response.status !== 202) {
        throw new Error(`seed import for ${movie.title} returned ${response.status}`);
      }

      await response.body?.cancel().catch(() => {});
    } finally {
      clearTimeout(timer);
    }
  }
}

async function waitForSeededState() {
  const expectedGenres = ALL_SEED_MOVIES.flatMap((movie) =>
    movie.genre.split(',').map((name) => name.trim()),
  );
  const deadline = Date.now() + WAIT_BUDGET_MS;

  while (Date.now() < deadline) {
    const remaining = deadline - Date.now();
    const [browse, genres] = await Promise.all([
      readJson(
        `${BASE_URL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=20`,
        {},
        remaining,
      ),
      readJson(`${BASE_URL}/api/genres`, {}, remaining),
    ]);
    const genreNames = new Set(genres.map((genre) => genre.name));
    const moviesEnriched = ALL_SEED_MOVIES.every((seed) =>
      browse.items.some(
        (movie) => movie.title === seed.title && movie.enrichmentStatus === 'Enriched',
      ),
    );
    const genresPresent = expectedGenres.every((name) => genreNames.has(name));

    if (moviesEnriched && genresPresent) {
      return;
    }

    await sleep(500);
  }

  throw new Error('seeded movies and genres were not observable within the wait budget');
}

function sqlText(value) {
  return `'${String(value).replaceAll("'", "''")}'`;
}

async function psql(statement, tuplesOnly = false) {
  const result = await compose(
    [
      'exec',
      '-T',
      'postgres',
      'psql',
      '-U',
      postgresUser,
      '-d',
      'lamuflix',
      ...(tuplesOnly ? ['-t', '-A'] : []),
      '-v',
      'ON_ERROR_STOP=1',
      '-c',
      statement,
    ],
    { allowFailure: true },
  );
  if (result.code !== 0) {
    throw new Error(`outside-library seed failed: ${sanitize(result.stderr || result.stdout)}`);
  }
  return result.stdout.trim();
}

async function seedOutsideLibraryRecommendations() {
  const titles = SEED_MOVIES.map((movie) => sqlText(movie.title)).join(', ');
  const context = JSON.parse(readFileSync(contextFile, 'utf8'));
  for (const fixture of context.outsideLibraryEvidence) {
    const recommendation = [
      'INSERT INTO movie_recommendations (source_movie_id, recommended_tmdb_id, title, release_year, poster_path)',
      `SELECT id, ${fixture.tmdbId}, ${sqlText(fixture.title)}, ${fixture.releaseYear}, NULL`,
      `FROM movies WHERE title IN (${titles})`,
      'ON CONFLICT (source_movie_id, recommended_tmdb_id) DO UPDATE',
      'SET title = EXCLUDED.title, release_year = EXCLUDED.release_year, poster_path = EXCLUDED.poster_path;',
    ].join('\n');
    await psql(recommendation);

    const evidence = [
      'INSERT INTO outside_library_candidate_evidence',
      '  (tmdb_id, imdb_id, collection_id, rating, votes, outcome, expires_at_utc)',
      'VALUES (',
      `  ${fixture.tmdbId},`,
      `  ${fixture.imdbId === null ? 'NULL' : sqlText(fixture.imdbId)},`,
      `  ${fixture.collectionId === null ? 'NULL' : fixture.collectionId},`,
      `  ${fixture.rating === null ? 'NULL' : fixture.rating},`,
      `  ${fixture.votes === null ? 'NULL' : fixture.votes},`,
      `  ${sqlText(fixture.outcome)},`,
      "  now() + interval '30 days')",
      'ON CONFLICT (tmdb_id) DO UPDATE SET',
      '  imdb_id = EXCLUDED.imdb_id,',
      '  collection_id = EXCLUDED.collection_id,',
      '  rating = EXCLUDED.rating,',
      '  votes = EXCLUDED.votes,',
      '  outcome = EXCLUDED.outcome,',
      '  expires_at_utc = EXCLUDED.expires_at_utc;',
    ].join('\n');
    await psql(evidence);
  }
}

async function seedDev589SmokeRecommendations() {
  const { marked, candidate, decoy, collectionId, seedTitle, markedSeedTitle, markedImdbId } =
    DEV589_SMOKE_FIXTURE;
  const singleSeed = [
    'INSERT INTO movie_recommendations (source_movie_id, recommended_tmdb_id, title, release_year, poster_path)',
  ];
  for (const fixture of [decoy, candidate]) {
    await psql(
      [
        ...singleSeed,
        `SELECT id, ${fixture.tmdbId}, ${sqlText(fixture.title)}, ${fixture.releaseYear}, NULL`,
        `FROM movies WHERE title = ${sqlText(seedTitle)}`,
        'ON CONFLICT (source_movie_id, recommended_tmdb_id) DO NOTHING;',
      ].join('\n'),
    );
  }
  await psql(
    [
      ...singleSeed,
      `SELECT id, ${marked.tmdbId}, ${sqlText(marked.title)}, ${marked.releaseYear}, NULL`,
      `FROM movies WHERE title = ${sqlText(markedSeedTitle)}`,
      'ON CONFLICT (source_movie_id, recommended_tmdb_id) DO NOTHING;',
    ].join('\n'),
  );

  const evidence = (tmdbId, imdbId, rating, votes, outcome) =>
    [
      'INSERT INTO outside_library_candidate_evidence',
      '  (tmdb_id, imdb_id, collection_id, rating, votes, outcome, expires_at_utc)',
      'VALUES (',
      `  ${tmdbId},`,
      `  ${imdbId === null ? 'NULL' : sqlText(imdbId)},`,
      `  ${collectionId},`,
      `  ${rating === null ? 'NULL' : rating},`,
      `  ${votes === null ? 'NULL' : votes},`,
      `  ${sqlText(outcome)},`,
      "  now() + interval '30 days')",
      'ON CONFLICT (tmdb_id) DO NOTHING;',
    ].join('\n');
  await psql(evidence(decoy.tmdbId, null, null, null, 'ConfirmedAbsence'));
  await psql(evidence(candidate.tmdbId, null, null, null, 'ConfirmedAbsence'));
  await psql(evidence(marked.tmdbId, markedImdbId, 5.0, 500, 'Complete'));
}

async function captureDev589Proof() {
  const proof = {
    generatedAt: new Date().toISOString(),
    commit: gitHead(),
    choices: JSON.parse(
      await psql(
        "select coalesce((select json_agg(row_to_json(t)) from (select tmdb_id, choice, title from outside_library_choices order by tmdb_id) t), '[]');",
        true,
      ),
    ),
    markedTitleRecommendations: JSON.parse(
      await psql(
        "select coalesce((select json_agg(row_to_json(t)) from (select marked_tmdb_id, recommended_tmdb_id, title, release_year, poster_path from marked_title_recommendations order by marked_tmdb_id, recommended_tmdb_id) t), '[]');",
        true,
      ),
    ),
    dev589LibraryRecommendations: JSON.parse(
      await psql(
        `select coalesce((select json_agg(row_to_json(t)) from (select source_movie_id, recommended_tmdb_id, title from movie_recommendations where recommended_tmdb_id in (${DEV589_SMOKE_FIXTURE.marked.tmdbId}, ${DEV589_SMOKE_FIXTURE.candidate.tmdbId}, ${DEV589_SMOKE_FIXTURE.decoy.tmdbId}) order by recommended_tmdb_id) t), '[]');`,
        true,
      ),
    ),
  };
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(
    path.join(evidenceDir, 'dev589-proof-db.json'),
    `${JSON.stringify(proof, null, 2)}\n`,
  );
  log(
    `DEV-589 proof: choices ${proof.choices.length}, marked rows ${proof.markedTitleRecommendations.length}, library rows ${proof.dev589LibraryRecommendations.length}`,
  );
}

async function captureRolloutReadback() {
  const settings = JSON.parse(readFileSync(settingsFile, 'utf8'));
  const configured = settings.Omdb?.Quota?.DailyLimit;
  if (configured !== DAILY_ALLOWANCE || configured <= 0) {
    throw new Error('provisioned daily allowance is missing from generated settings');
  }

  const usage = Number(
    await psql(
      'select coalesce(sum(request_count), 0) from omdb_daily_usage where usage_date = current_date;',
      true,
    ),
  );
  if (!Number.isFinite(usage) || usage <= 0 || usage > configured) {
    throw new Error(`charged OMDb usage ${usage} is outside the provisioned allowance`);
  }

  const evidenceCount = Number(
    await psql('select count(*) from outside_library_candidate_evidence;', true),
  );
  const receipt = {
    generatedAt: new Date().toISOString(),
    commit: gitHead(),
    migration: 'outside_library_candidate_evidence present and seeded',
    candidateEvidenceRows: evidenceCount,
    configuredDailyAllowance: configured,
    chargedUsageCount: usage,
  };
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(
    path.join(evidenceDir, 'q4-rollout-receipt.json'),
    `${JSON.stringify(receipt, null, 2)}\n`,
  );
  log(
    `Q4 readback: candidate evidence rows ${evidenceCount}, charged OMDb usage ${usage}/${configured}`,
  );
}

async function readStreamBytes(movieId, rangeHeader, { timeoutMs = WAIT_BUDGET_MS } = {}) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), Math.max(timeoutMs, 1));
  const headers = rangeHeader ? { Range: rangeHeader } : {};
  try {
    const response = await fetch(`${BASE_URL}/api/movies/${movieId}/stream`, {
      headers,
      signal: controller.signal,
    });
    const body = Buffer.from(await response.arrayBuffer());
    return {
      status: response.status,
      headers: {
        contentType: response.headers.get('content-type'),
        contentLength: response.headers.get('content-length'),
        contentRange: response.headers.get('content-range'),
        acceptRanges: response.headers.get('accept-ranges'),
        contentDisposition: response.headers.get('content-disposition'),
        nosniff: response.headers.get('x-content-type-options'),
        etag: response.headers.get('etag'),
        lastModified: response.headers.get('last-modified'),
      },
      body,
    };
  } finally {
    clearTimeout(timer);
  }
}

function requireStream(condition, message) {
  if (!condition) {
    throw new Error(`stream acceptance: ${message}`);
  }
}

async function assertFullResponse(movieId, sourceBytes, sourceName, records) {
  const full = await readStreamBytes(movieId, null);
  const record = {
    case: 'full',
    source: sourceName,
    sourceLength: sourceBytes.length,
    requestedRange: null,
    status: full.status,
    headers: full.headers,
    byteExact: null,
  };
  records.push(record);

  requireStream(full.status === 200, `${sourceName}: no-Range must be 200, got ${full.status}`);
  requireStream(
    full.headers.acceptRanges === 'bytes',
    `${sourceName}: Accept-Ranges must be bytes, got ${full.headers.acceptRanges}`,
  );
  requireStream(
    full.headers.nosniff === 'nosniff',
    `${sourceName}: X-Content-Type-Options must be nosniff, got ${full.headers.nosniff}`,
  );
  requireStream(
    full.headers.contentLength === String(sourceBytes.length),
    `${sourceName}: Content-Length must be ${sourceBytes.length}, got ${full.headers.contentLength}`,
  );
  requireStream(
    full.headers.contentDisposition === null,
    `${sourceName}: no Content-Disposition expected, got ${full.headers.contentDisposition}`,
  );
  requireStream(
    full.headers.etag === null && full.headers.lastModified === null,
    `${sourceName}: no entityTag/lastModified validators expected`,
  );
  requireStream(
    Buffer.compare(full.body, sourceBytes) === 0,
    `${sourceName}: full body must be byte-exact to the source`,
  );
  record.byteExact = true;
  return full;
}

async function assertRangeSlice(movieId, sourceBytes, sourceName, rangeHeader, records) {
  const expectedMatch = /^bytes=(\d+)-(\d*)$/.exec(rangeHeader);
  requireStream(expectedMatch !== null, `${sourceName}: test range must be a single bytes range`);

  const start = Number(expectedMatch[1]);
  const end = expectedMatch[2] === '' ? sourceBytes.length - 1 : Number(expectedMatch[2]);
  const slice = sourceBytes.subarray(start, end + 1);
  const response = await readStreamBytes(movieId, rangeHeader);
  const record = {
    case: 'range',
    source: sourceName,
    sourceLength: sourceBytes.length,
    requestedRange: rangeHeader,
    status: response.status,
    headers: response.headers,
    expectedContentRange: `bytes ${start}-${end}/${sourceBytes.length}`,
    byteExact: null,
  };
  records.push(record);

  requireStream(
    response.status === 206,
    `${sourceName} ${rangeHeader}: satisfiable range must be 206, got ${response.status}`,
  );
  requireStream(
    response.headers.contentRange === `bytes ${start}-${end}/${sourceBytes.length}`,
    `${sourceName} ${rangeHeader}: Content-Range must be bytes ${start}-${end}/${sourceBytes.length}, got ${response.headers.contentRange}`,
  );
  requireStream(
    response.headers.contentLength === String(slice.length),
    `${sourceName} ${rangeHeader}: Content-Length must be ${slice.length}, got ${response.headers.contentLength}`,
  );
  requireStream(
    response.headers.acceptRanges === 'bytes',
    `${sourceName} ${rangeHeader}: Accept-Ranges must be bytes`,
  );
  requireStream(
    response.headers.nosniff === 'nosniff',
    `${sourceName} ${rangeHeader}: nosniff must be set on 206`,
  );
  requireStream(
    Buffer.compare(response.body, slice) === 0,
    `${sourceName} ${rangeHeader}: body must equal the requested source slice`,
  );
  record.byteExact = true;
  return response;
}

async function assertBeyondEof(movieId, sourceBytes, sourceName, records) {
  const rangeHeader = `bytes=${sourceBytes.length}-${sourceBytes.length + 100}`;
  const response = await readStreamBytes(movieId, rangeHeader);
  const record = {
    case: 'beyond-eof',
    source: sourceName,
    sourceLength: sourceBytes.length,
    requestedRange: rangeHeader,
    status: response.status,
    headers: response.headers,
    expectedContentRange: `bytes */${sourceBytes.length}`,
  };
  records.push(record);

  requireStream(
    response.status === 416,
    `${sourceName}: beyond-EOF range must be 416, got ${response.status}`,
  );
  requireStream(
    response.headers.contentRange === `bytes */${sourceBytes.length}`,
    `${sourceName}: 416 Content-Range must be bytes */${sourceBytes.length}, got ${response.headers.contentRange}`,
  );
  return response;
}

async function characterizeRanges(movieId, sourceBytes, sourceName, records) {
  const cases = [
    { range: 'bytes=abc', label: 'malformed' },
    { range: 'items=0-10', label: 'unsupported-unit' },
    { range: 'bytes=0-10,20-30', label: 'multiple' },
    { range: 'bytes=-0', label: 'zero-suffix' },
  ];
  for (const item of cases) {
    try {
      const response = await readStreamBytes(movieId, item.range);
      records.push({
        case: `characterization:${item.label}`,
        source: sourceName,
        sourceLength: sourceBytes.length,
        requestedRange: item.range,
        status: response.status,
        headers: response.headers,
        note: 'characterization only; framework behaviour is not a frozen contract',
      });
    } catch (error) {
      records.push({
        case: `characterization:${item.label}`,
        source: sourceName,
        requestedRange: item.range,
        note: `characterization only; transport error ${sanitize(error.message)}`,
      });
    }
  }
}

async function playbackEventCount(movieId) {
  const result = await compose(
    [
      'exec',
      '-T',
      'postgres',
      'psql',
      '-U',
      postgresUser,
      '-d',
      'lamuflix',
      '-t',
      '-A',
      '-c',
      `select count(*) from playback_events where movie_id = ${movieId}`,
    ],
    { allowFailure: true },
  );
  if (result.code !== 0) {
    throw new Error(`playback_events count failed: ${sanitize(result.stderr || result.stdout)}`);
  }
  return Number(result.stdout.trim());
}

async function assertNoPlaybackSideEffects(movieId, sourceName, records) {
  const before = await playbackEventCount(movieId);
  const streamed = await readStreamBytes(movieId, null);
  const after = await playbackEventCount(movieId);
  records.push({
    case: 'localplay-false-stream',
    source: sourceName,
    status: streamed.status,
    playbackEventsBefore: before,
    playbackEventsAfter: after,
    note: 'Features.LocalPlay=false; stream succeeded with no playback history write',
  });

  requireStream(
    streamed.status === 200,
    `${sourceName}: LocalPlay=false stream must still succeed with 200, got ${streamed.status}`,
  );
  requireStream(
    before === 0 && after === 0,
    `${sourceName}: no playback_events rows must be written by streaming (before=${before}, after=${after})`,
  );
}

async function runStreamAcceptance() {
  mkdirSync(evidenceDir, { recursive: true });
  const records = [];

  for (const movie of SEED_MOVIES) {
    const sourcePath = path.join(libraryDir, movie.relativePath, movie.source);
    const sourceBytes = readFileSync(sourcePath);
    requireStream(
      sourceBytes.length > 0,
      `${movie.source}: acceptance source must be non-empty, got ${sourceBytes.length} bytes`,
    );

    const browse = await readJson(
      `${BASE_URL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=20`,
    );
    const entry = browse.items.find((item) => item.title === movie.title);
    requireStream(entry !== undefined, `${movie.title}: seeded movie must be browsable`);

    await assertFullResponse(entry.id, sourceBytes, movie.source, records);
    await assertRangeSlice(entry.id, sourceBytes, movie.source, 'bytes=0-1023', records);
    await assertRangeSlice(
      entry.id,
      sourceBytes,
      movie.source,
      `bytes=${sourceBytes.length - 512}-${sourceBytes.length - 1}`,
      records,
    );
    await assertRangeSlice(entry.id, sourceBytes, movie.source, 'bytes=1024-', records);
    await assertBeyondEof(entry.id, sourceBytes, movie.source, records);
    await characterizeRanges(entry.id, sourceBytes, movie.source, records);

    const sequential = [0, 4096, 8192, 12288];
    for (const offset of sequential) {
      const end = Math.min(offset + 1023, sourceBytes.length - 1);
      await assertRangeSlice(
        entry.id,
        sourceBytes,
        movie.source,
        `bytes=${offset}-${end}`,
        records,
      );
    }

    const backwards = [12288, 4096];
    for (const offset of backwards) {
      const end = Math.min(offset + 1023, sourceBytes.length - 1);
      await assertRangeSlice(
        entry.id,
        sourceBytes,
        movie.source,
        `bytes=${offset}-${end}`,
        records,
      );
    }

    await assertNoPlaybackSideEffects(entry.id, movie.source, records);
  }

  const seekSource = SEED_MOVIES[0];
  const seekBytes = readFileSync(path.join(libraryDir, seekSource.relativePath, seekSource.source));
  writeFileSync(
    streamEvidenceFile,
    `${JSON.stringify(
      {
        baseURL: BASE_URL,
        transport: 'web nginx /api proxy at http://localhost:3000',
        commit: process.env.GITHUB_SHA ?? gitHead(),
        generatedAt: new Date().toISOString(),
        browserSeekSource: {
          title: seekSource.title,
          file: seekSource.source,
          length: seekBytes.length,
        },
        cases: records,
      },
      null,
      2,
    )}\n`,
  );
  log(
    `stream acceptance: ${records.length} cases recorded through nginx to ${composePath(streamEvidenceFile)}`,
  );
}

function parseShard(raw = process.env.E2E_SHARD) {
  if (raw === undefined || raw === null || raw.trim() === '') {
    return null;
  }
  const match = /^(\d+)\/(\d+)$/.exec(raw.trim());
  if (!match) {
    throw new Error(`Invalid E2E_SHARD "${raw}": expected <shard>/<total>`);
  }
  const shard = Number(match[1]);
  const total = Number(match[2]);
  if (
    !Number.isSafeInteger(shard) ||
    !Number.isSafeInteger(total) ||
    total < 1 ||
    shard < 1 ||
    shard > total
  ) {
    throw new Error(`Invalid E2E_SHARD "${raw}": expected 1 <= shard <= total`);
  }
  return { shard, total };
}

function partitionSpecs(specs, total, getWeight) {
  const buckets = Array.from({ length: total }, () => ({ weight: 0, specs: [] }));
  const weighted = specs
    .map((name) => ({ name, weight: getWeight(name) }))
    .sort((left, right) => right.weight - left.weight || left.name.localeCompare(right.name));
  for (const item of weighted) {
    let target = buckets[0];
    for (let i = 1; i < buckets.length; i++) {
      if (buckets[i].weight < target.weight) {
        target = buckets[i];
      }
    }
    target.weight += item.weight;
    target.specs.push(item.name);
  }
  for (const bucket of buckets) {
    bucket.specs.sort((left, right) => left.localeCompare(right));
  }
  return buckets.map((bucket) => bucket.specs);
}

function selectSpecs(shardSpec = parseShard()) {
  const specs = readdirSync(scriptDir)
    .filter((name) => name.endsWith('.e2e.ts'))
    .sort((left, right) => left.localeCompare(right));
  const selected = SMOKE_MODE
    ? specs.filter((name) => name === DEV471_SPEC)
    : DEV589_MODE
      ? specs.filter((name) => name === DEV589_SPEC)
      : specs.filter((name) => name !== DEV471_SPEC && name !== DEV589_SPEC);
  const filter = process.env.E2E_SPEC_FILTER;
  const filtered = filter ? selected.filter((name) => name.includes(filter)) : selected;
  if (!shardSpec || SMOKE_MODE || DEV589_MODE) {
    return filtered;
  }
  const sharded = partitionSpecs(
    filtered,
    shardSpec.total,
    (name) => statSync(path.join(scriptDir, name)).size,
  )[shardSpec.shard - 1];
  log(
    `e2e shard ${shardSpec.shard}/${shardSpec.total}: ${sharded.length} specs (${sharded.join(', ')})`,
  );
  return sharded;
}

async function runPlaywright(shardSpec) {
  const specs = selectSpecs(shardSpec);
  if (specs.length === 0) {
    log(`No smoke specs selected for this run; verified stack readiness and seeding only.`);
    return 0;
  }

  try {
    const result = await execFileAsync(
      process.execPath,
      [
        path.join(webDir, 'node_modules', '@playwright', 'test', 'cli.js'),
        'test',
        '--config',
        path.join(webDir, 'playwright.config.ts'),
        ...specs.map((name) =>
          path.relative(webDir, path.join(scriptDir, name)).replaceAll('\\', '/'),
        ),
      ],
      {
        cwd: webDir,
        env: {
          ...process.env,
          E2E_CONTEXT_FILE: contextFile,
          E2E_WAIT_BUDGET_MS: String(WAIT_BUDGET_MS),
          E2E_SEEK_EVIDENCE_FILE: seekEvidenceFile,
        },
        timeout: STACK_START_TIMEOUT_MS,
        maxBuffer: 20 * 1024 * 1024,
        windowsHide: true,
      },
    );
    process.stdout.write(result.stdout ?? '');
    process.stderr.write(result.stderr ?? '');
    return 0;
  } catch (error) {
    process.stdout.write(error.stdout ?? '');
    process.stderr.write(error.stderr ?? '');
    return typeof error.code === 'number' ? error.code : 1;
  }
}

async function collectEvidence() {
  mkdirSync(evidenceDir, { recursive: true });
  const logs = await compose(['logs', '--no-color'], {
    allowFailure: true,
    timeout: TEARDOWN_TIMEOUT_MS,
  });
  writeFileSync(path.join(evidenceDir, 'compose.log'), sanitize(`${logs.stdout}${logs.stderr}`));

  const stubLogs = await compose(['logs', '--no-color', STUB_SERVICE], {
    allowFailure: true,
    timeout: TEARDOWN_TIMEOUT_MS,
  });
  writeFileSync(
    path.join(evidenceDir, 'stub.log'),
    sanitize(`${stubLogs.stdout}${stubLogs.stderr}`),
  );
}

function testResultFiles(directory) {
  if (!existsSync(directory)) {
    return [];
  }

  const files = [];
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const full = path.join(directory, entry.name);
    if (entry.isDirectory()) {
      files.push(...testResultFiles(full));
    } else {
      files.push(full);
    }
  }
  return files;
}

function hasFailureEvidence() {
  const resultsDir = path.join(runtimeDir, 'test-results');
  return testResultFiles(resultsDir).some((file) => file.endsWith('.png'));
}

function buildUploadAllowlist() {
  const files = [];
  if (existsSync(evidenceDir)) {
    files.push(...testResultFiles(evidenceDir).filter((file) => file.endsWith('.log')));
    for (const evidence of [streamEvidenceFile, seekEvidenceFile]) {
      if (existsSync(evidence)) {
        files.push(evidence);
      }
    }
  }

  const resultsDir = path.join(runtimeDir, 'test-results');
  files.push(...testResultFiles(resultsDir).filter((file) => file.endsWith('.png')));

  const allowlist = files.map((file) => composePath(path.relative(runtimeDir, file)));
  writeFileSync(
    path.join(runtimeDir, 'upload-allowlist.json'),
    `${JSON.stringify({ files: allowlist }, null, 2)}\n`,
  );
  return files;
}

function scanEvidenceForSecrets() {
  const files = buildUploadAllowlist();
  for (const file of files) {
    if (!file.endsWith('.log') && !file.endsWith('.json')) {
      continue;
    }

    const text = readFileSync(file, 'utf8');
    if (secrets.some((secret) => text.includes(secret))) {
      writeFileSync(
        path.join(runtimeDir, 'upload-blocked.txt'),
        `unsafe evidence file: ${path.basename(file)}\n`,
      );
      return false;
    }
  }

  return true;
}

async function teardown() {
  await stubControl('release-all', [], { allowFailure: true });
  await compose(['down', '-v', '--remove-orphans'], {
    allowFailure: true,
    timeout: TEARDOWN_TIMEOUT_MS,
  });
}

async function startStack() {
  const args = [
    'up',
    '-d',
    '--wait',
    '--wait-timeout',
    String(Math.ceil(WAIT_BUDGET_MS / 1000)),
    'postgres',
    'rabbitmq',
    'api',
    'web',
    'omdb-stub',
  ];
  let lastError;
  for (let attempt = 1; attempt <= STACK_START_ATTEMPTS; attempt++) {
    try {
      await compose(args, { timeout: STACK_START_TIMEOUT_MS });
      return;
    } catch (error) {
      lastError = error;
      if (attempt >= STACK_START_ATTEMPTS || !isTransientStartupFailure(error.message)) {
        throw error;
      }
      log(`stack startup attempt ${attempt} hit a transient registry error; retrying`);
      await sleep(STACK_START_RETRY_DELAY_MS);
    }
  }
  throw lastError;
}

async function main() {
  try {
    const shardSpec = parseShard();
    prepare();
    await assertPortFree();
    await startStack();
    await waitForStub();
    await assertNoUnexpectedProviderRequests();
    await seedMovies();
    await waitForSeededState();
    await seedOutsideLibraryRecommendations();
    if (DEV589_MODE) {
      await seedDev589SmokeRecommendations();
    }
    await assertNoUnexpectedProviderRequests();
    if (!shardSpec || shardSpec.shard === 1) {
      await runStreamAcceptance();
      await captureRolloutReadback();
    } else {
      log(
        `e2e shard ${shardSpec.shard}/${shardSpec.total}: skipping stream acceptance and rollout readback (covered by shard 1)`,
      );
    }
    exitCode = await runPlaywright(shardSpec);
    if (DEV589_MODE && exitCode === 0) {
      await captureDev589Proof();
    }
    await assertNoUnexpectedProviderRequests();
  } catch (error) {
    exitCode = 1;
    process.stderr.write(`e2e failed: ${sanitize(error.message)}\n`);
  } finally {
    if (exitCode !== 0 || hasFailureEvidence()) {
      await collectEvidence().catch((evidenceError) => {
        process.stderr.write(`evidence collection failed: ${sanitize(evidenceError.message)}\n`);
      });
    }
    await teardown();
  }

  if (!scanEvidenceForSecrets()) {
    process.stderr.write('Upload blocked: generated secret value found in evidence.\n');
    exitCode = 1;
  }

  process.exitCode = exitCode;
}

main().catch((error) => {
  process.stderr.write(`e2e failed: ${sanitize(error.message)}\n`);
  process.exitCode = 1;
});
