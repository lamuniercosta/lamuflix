import { readFileSync, readdirSync } from 'node:fs';
import { createServer, request as httpRequest } from 'node:http';
import { createServer as createHttpsServer } from 'node:https';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const HOST = process.env.E2E_STUB_BIND_HOST ?? '127.0.0.1';
const CONTROL_HOST = process.env.E2E_STUB_CONTROL_HOST ?? '127.0.0.1';
const PORT = Number(process.env.E2E_STUB_PORT ?? '18080');
const TLS_PORT = Number(process.env.E2E_STUB_TLS_PORT ?? '18443');
const WAIT_BUDGET_MS = Number(process.env.E2E_WAIT_BUDGET_MS ?? '120000');
const RESPONSES_FILE = process.env.E2E_STUB_RESPONSES_FILE;
const FIXTURES_DIR =
  process.env.E2E_STUB_FIXTURES_DIR ??
  resolve(dirname(fileURLToPath(import.meta.url)), '..', '..', 'tests', 'fakes');
const TLS_CERT_FILE = process.env.E2E_STUB_TLS_CERT_FILE;
const TLS_KEY_FILE = process.env.E2E_STUB_TLS_KEY_FILE;
const CONTROL_PREFIX = '/__e2e/';
const SUPPORTED_MAPPING_FIELDS = new Set([
  'method',
  'path',
  'urlPath',
  'query',
  'status',
  'headers',
  'jsonBody',
  'bodyFileName',
]);
const CREDENTIAL_QUERY_PARAMETERS = {
  omdb: ['apikey'],
  tmdb: ['api_key'],
  opensubtitles: [],
  ollama: [],
};
const SEARCH_PATH = '/api/v1/subtitles';
const DOWNLOAD_PATH = '/api/v1/download';
const SUBTITLE_DOWNLOAD_PREFIX = '/download/';
const SUBTITLE_RESET_AFTER_MS = (17 * 60 + 9) * 60 * 1000;
let subtitleApiKey = process.env.E2E_STUB_SUBTITLE_API_KEY ?? '';
const LINK_BASE_URL = process.env.E2E_STUB_LINK_BASE_URL
  ? new URL(process.env.E2E_STUB_LINK_BASE_URL)
  : null;
const LINK_HOST = LINK_BASE_URL?.hostname ?? process.env.E2E_STUB_LINK_HOST ?? 'localhost';
const LINK_PORT = Number(process.env.E2E_STUB_LINK_PORT ?? LINK_BASE_URL?.port ?? TLS_PORT);
const FAKE_SETTINGS_FILE = process.env.E2E_FAKE_SETTINGS_FILE;
const FAKE_MODE = process.env.E2E_STUB_FAKE_MODE === 'true';
const FAKE_ENDPOINT_HOST = process.env.E2E_STUB_FAKE_HOST ?? '127.0.0.1';
const FAKE_ENDPOINT_HTTP_PORT = Number(process.env.E2E_STUB_FAKE_HTTP_PORT ?? PORT);
const FAKE_ENDPOINT_HTTPS_PORT = Number(process.env.E2E_STUB_FAKE_HTTPS_PORT ?? TLS_PORT);
const FAKE_ENDPOINT_SCHEME = process.env.E2E_STUB_FAKE_SCHEME ?? 'http';
const FAKE_PROVIDER_ENV_OVERRIDES = [
  'Omdb__BaseUrl',
  'Omdb__ApiKey',
  'Tmdb__BaseUrl',
  'Tmdb__ApiKey',
  'Subtitles__OpenSubtitles__BaseUrl',
  'Subtitles__OpenSubtitles__ApiKey',
  'Ollama__Endpoint',
];
const FAKE_PROVIDER_ENDPOINTS = [
  {
    service: 'omdb',
    label: 'Omdb',
    section: 'Omdb',
    field: 'BaseUrl',
    port: FAKE_ENDPOINT_HTTP_PORT,
    secure: FAKE_ENDPOINT_SCHEME === 'https',
  },
  {
    service: 'tmdb',
    label: 'Tmdb',
    section: 'Tmdb',
    field: 'BaseUrl',
    port: FAKE_ENDPOINT_HTTP_PORT,
    secure: FAKE_ENDPOINT_SCHEME === 'https',
  },
  {
    service: 'opensubtitles',
    label: 'OpenSubtitles',
    section: 'Subtitles.OpenSubtitles',
    field: 'BaseUrl',
    port: FAKE_ENDPOINT_HTTPS_PORT,
    secure: true,
  },
  {
    service: 'ollama',
    label: 'Ollama',
    section: 'Ollama',
    field: 'Endpoint',
    port: FAKE_ENDPOINT_HTTP_PORT,
    secure: FAKE_ENDPOINT_SCHEME === 'https',
  },
];
const FAKE_SUBTITLE_PROVIDER = {
  movieTitle: 'Solaris',
  language: 'en',
  fileId: 549001,
  release: 'Solaris 1972 1080p DEV549-FAKE',
  downloadCount: 549,
  cueText: 'Fake subtitle served in fake mode.',
  srt: '1\n00:00:01,000 --> 00:00:03,000\nFake subtitle served in fake mode.\n',
};
const API_RATE_LIMIT_HEADERS = {
  'RateLimit-Limit': '5',
  'RateLimit-Remaining': '4',
  'RateLimit-Reset': '1',
  'X-RateLimit-Limit-Second': '5',
  'X-RateLimit-Remaining-Second': '4',
};
const IS_MAIN =
  process.argv[1] !== undefined && import.meta.url === pathToFileURL(resolve(process.argv[1])).href;

const arms = [];
const held = new Map();
const unexpectedRequests = [];
const subtitleProviderRequests = [];
let nextHoldId = 1;

function now() {
  return new Date().toISOString();
}

function log(event, details = {}) {
  process.stdout.write(`${JSON.stringify({ event, at: now(), ...details })}\n`);
}

function same(left, right) {
  return String(left ?? '').toLowerCase() === String(right ?? '').toLowerCase();
}

function sleep(milliseconds) {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

function loadFixture() {
  if (!RESPONSES_FILE) {
    throw new Error('E2E_STUB_RESPONSES_FILE is required');
  }

  const parsed = JSON.parse(readFileSync(RESPONSES_FILE, 'utf8'));
  if (!Array.isArray(parsed.responses)) {
    throw new Error('stub responses file must contain a responses array');
  }

  return { responses: parsed.responses, subtitleProvider: parsed.subtitleProvider ?? null };
}

function settingValue(settings, dottedPath) {
  return dottedPath
    .split('.')
    .reduce(
      (value, part) => (value === null || value === undefined ? undefined : value[part]),
      settings,
    );
}

function readFakeSettings() {
  if (!FAKE_SETTINGS_FILE) {
    throw new Error('fakes preflight failed on service-fakes: E2E_FAKE_SETTINGS_FILE is required');
  }

  if (!basename(FAKE_SETTINGS_FILE).includes('fakes')) {
    throw new Error(
      `fakes preflight failed on service-fakes: ${FAKE_SETTINGS_FILE} is not fake settings`,
    );
  }

  let settings;
  try {
    settings = JSON.parse(readFileSync(FAKE_SETTINGS_FILE, 'utf8'));
  } catch (error) {
    throw new Error(
      `fakes preflight failed on service-fakes: cannot read ${FAKE_SETTINGS_FILE} (${error.code ?? error.message})`,
      { cause: error },
    );
  }

  return settings;
}

export function runFakePreflight() {
  const settings = readFakeSettings();
  const overridden = FAKE_PROVIDER_ENV_OVERRIDES.filter((name) => process.env[name] !== undefined);
  if (overridden.length > 0) {
    throw new Error(
      `fakes preflight failed on service-fakes: provider env override ${overridden.join(', ')}`,
    );
  }

  for (const endpoint of FAKE_PROVIDER_ENDPOINTS) {
    const value = settingValue(settings, `${endpoint.section}.${endpoint.field}`);
    if (typeof value !== 'string' || value.length === 0) {
      throw new Error(
        `fakes preflight failed for provider ${endpoint.label} on service-fakes: ${endpoint.section}:${endpoint.field} is missing`,
      );
    }

    let url;
    try {
      url = new URL(value);
    } catch {
      throw new Error(
        `fakes preflight failed for provider ${endpoint.label} on service-fakes: ${endpoint.section}:${endpoint.field} is not a URL`,
      );
    }

    const expected = `${endpoint.secure ? 'https' : 'http'}://${FAKE_ENDPOINT_HOST}:${endpoint.port}/`;
    if (
      url.protocol !== `${endpoint.secure ? 'https' : 'http'}:` ||
      url.hostname !== FAKE_ENDPOINT_HOST ||
      url.port !== String(endpoint.port) ||
      url.pathname !== '/'
    ) {
      throw new Error(
        `fakes preflight failed for provider ${endpoint.label} on service-fakes: expected ${expected}, found ${value}`,
      );
    }

    if (endpoint.service !== 'ollama') {
      const key = settingValue(settings, `${endpoint.section}.ApiKey`);
      if (key !== 'fake-key') {
        throw new Error(
          `fakes preflight failed for provider ${endpoint.label} on service-fakes: ApiKey must be the fake-key placeholder`,
        );
      }
    }
  }

  for (const endpoint of FAKE_PROVIDER_ENDPOINTS) {
    let mappings;
    try {
      mappings = loadSharedMappings(
        endpoint.service,
        endpoint.service === 'opensubtitles'
          ? subtitleBodyValues(FAKE_SUBTITLE_PROVIDER)
          : endpoint.service === 'ollama'
            ? { model: 'all-minilm' }
            : {},
      );
    } catch (error) {
      throw new Error(
        `fakes preflight failed for provider ${endpoint.label} on service-fakes: ${error.message}`,
        { cause: error },
      );
    }

    if (mappings.length === 0) {
      throw new Error(
        `fakes preflight failed for provider ${endpoint.label} on service-fakes: no mappings in tests/fakes/${endpoint.service}`,
      );
    }
  }

  if (FAKE_SETTINGS_FILE) {
    subtitleApiKey = settingValue(settings, 'Subtitles.OpenSubtitles.ApiKey') ?? '';
  }

  log('fakes-preflight', { status: 'ok', settings: FAKE_SETTINGS_FILE });
}

function applyBodyTokens(text, values, path) {
  return text.replace(/\{\{(\w+)\}\}/g, (_, key) => {
    if (values[key] === undefined) {
      throw new Error(`Unresolved body token '{{${key}}}' in ${path}`);
    }

    return String(values[key]);
  });
}

function loadSharedBody(service, name, values = {}) {
  const path = join(FIXTURES_DIR, service, 'bodies', name);
  return JSON.parse(applyBodyTokens(readFileSync(path, 'utf8'), values, path));
}

export function loadSharedMappings(service, values = {}) {
  const folder = join(FIXTURES_DIR, service, 'mappings');
  return readdirSync(folder)
    .filter((file) => file.endsWith('.json'))
    .sort()
    .map((file) => parseSharedMapping(join(folder, file), service, values));
}

function parseSharedMapping(file, service, values) {
  const document = JSON.parse(readFileSync(file, 'utf8'));
  for (const field of Object.keys(document)) {
    if (!SUPPORTED_MAPPING_FIELDS.has(field)) {
      throw new Error(`Unsupported mapping field '${field}' in ${file}`);
    }
  }

  if (
    typeof document.method !== 'string' ||
    (document.path === undefined) === (document.urlPath === undefined)
  ) {
    throw new Error(`Mapping must have one method and exactly one path form: ${file}`);
  }

  if (!Number.isInteger(document.status)) {
    throw new Error(`Mapping must have an integer status: ${file}`);
  }

  const hasInline = document.jsonBody !== undefined;
  const hasFile = document.bodyFileName !== undefined;
  if (hasInline === hasFile) {
    throw new Error(`Mapping must have exactly one of jsonBody and bodyFileName: ${file}`);
  }

  const excluded = new Set(CREDENTIAL_QUERY_PARAMETERS[service] ?? []);
  const query = {};
  for (const [name, value] of Object.entries(document.query ?? {})) {
    if (excluded.has(name)) {
      continue;
    }

    if (typeof value !== 'string') {
      throw new Error(`Unsupported query matcher on '${name}' in ${file}`);
    }

    query[name] = value;
  }

  for (const [name, value] of Object.entries(document.headers ?? {})) {
    if (typeof value !== 'string') {
      throw new Error(`Unsupported header value on '${name}' in ${file}`);
    }
  }

  const body = hasInline
    ? JSON.parse(applyBodyTokens(JSON.stringify(document.jsonBody), values, file))
    : loadSharedBodyFromMapping(service, document.bodyFileName, file, values);
  return {
    method: document.method.toUpperCase(),
    path: document.path ?? document.urlPath,
    query,
    status: document.status,
    headers: document.headers ?? {},
    body,
  };
}

function loadSharedBodyFromMapping(service, name, file, values) {
  if (typeof name !== 'string' || name.includes('..') || name.startsWith('/')) {
    throw new Error(`Invalid bodyFileName in ${file}`);
  }

  const path = join(FIXTURES_DIR, service, name);
  return JSON.parse(applyBodyTokens(readFileSync(path, 'utf8'), values, path));
}

export function matchesSharedMapping(mapping, url, method, pathname = url.pathname) {
  if (mapping.method !== method.toUpperCase() || mapping.path !== pathname) {
    return false;
  }

  return Object.entries(mapping.query).every(
    ([name, value]) => url.searchParams.get(name) === value,
  );
}

function foundBody(title, year) {
  const template = loadSharedBody('omdb', 'found-generic.json', {
    title: String(title ?? ''),
    year: String(year ?? ''),
  });
  template.Title = String(title ?? '');
  template.Year = String(year ?? '');
  return template;
}

function responseFor(responses, title, year) {
  return responses.find((entry) => same(entry.title, title))?.body ?? foundBody(title, year);
}

function sendJson(response, statusCode, payload) {
  if (response.writableEnded || response.destroyed) {
    return;
  }

  const body = JSON.stringify(payload);
  response.writeHead(statusCode, {
    'content-type': 'application/json',
    'content-length': Buffer.byteLength(body),
  });
  response.end(body);
}

function readBody(request) {
  return new Promise((resolve, reject) => {
    let body = '';
    request.setEncoding('utf8');
    request.on('data', (chunk) => {
      body += chunk;
    });
    request.on('end', () => {
      if (body.length === 0) {
        resolve({});
        return;
      }

      try {
        resolve(JSON.parse(body));
      } catch (error) {
        reject(error);
      }
    });
    request.on('error', reject);
  });
}

function recordUnexpected(title, year, reason) {
  unexpectedRequests.push({ title: title ?? null, year: year ?? null, reason, at: now() });
  log('unexpected-provider-request', { title: title ?? null, year: year ?? null, reason });
}

function rejectUnexpected(response, title, year, reason) {
  recordUnexpected(title, year, reason);
  sendJson(response, 500, { Response: 'False', Error: 'Unexpected provider request' });
}

function hold(response, title, year) {
  const id = nextHoldId;
  nextHoldId += 1;
  held.set(id, { id, title, year, response, released: false });
  response.on('close', () => {
    held.delete(id);
  });
  log('provider-request-held', { title, year });
}

function clearArms(title) {
  for (let index = arms.length - 1; index >= 0; index -= 1) {
    if (!title || same(arms[index].title, title)) {
      const [removed] = arms.splice(index, 1);
      log('provider-arm-cleared', { title: removed.title, year: removed.year });
    }
  }
}

function releaseHeld(responses, title) {
  let released = 0;
  for (const record of held.values()) {
    if (title && !same(record.title, title)) {
      continue;
    }

    if (record.released) {
      continue;
    }

    record.released = true;
    released += 1;
    sendJson(record.response, 200, responseFor(responses, record.title, record.year));
    log('provider-response-released', { title: record.title, year: record.year });
  }

  return released;
}

async function drainHolds() {
  const deadline = Date.now() + WAIT_BUDGET_MS;
  while (held.size > 0 && Date.now() < deadline) {
    await sleep(25);
  }

  if (held.size > 0) {
    throw new Error('held provider requests did not drain within the wait budget');
  }
}

async function handleProvider(request, response, url, responses, sharedMappings) {
  if (url.pathname !== '/' && url.pathname !== '') {
    rejectUnexpected(response, null, null, 'request-path');
    return;
  }

  const shared = sharedMappings.find((mapping) =>
    matchesSharedMapping(mapping, url, request.method),
  );
  if (shared) {
    sendJson(response, shared.status, shared.body);
    return;
  }

  const title = url.searchParams.get('t');
  const year = url.searchParams.get('y');
  const imdbId = url.searchParams.get('i');
  if (imdbId) {
    const known = responses.find((entry) => entry.manual && entry.body.imdbID === imdbId);
    if (!known) {
      rejectUnexpected(response, null, year, 'unknown-imdb-id');
      return;
    }
    sendJson(response, 200, known.body);
    return;
  }

  const search = url.searchParams.get('s');
  const manual = responses.find((entry) => entry.manual && same(entry.title, title ?? search));
  if (manual) {
    sendJson(response, 200, { Response: 'False', Error: 'Movie not found!' });
    return;
  }

  if (!title) {
    rejectUnexpected(response, null, year, 'missing-title');
    return;
  }

  const armIndex = arms.findIndex((arm) => same(arm.title, title));
  if (armIndex >= 0) {
    arms.splice(armIndex, 1);
    hold(response, title, year);
    return;
  }

  const known = responses.find((entry) => same(entry.title, title));
  if (!known) {
    rejectUnexpected(response, title, year, 'unknown-title');
    return;
  }

  sendJson(response, 200, known.body);
}

function isTmdbPath(pathname) {
  return (
    pathname.startsWith('/find') ||
    pathname.startsWith('/search/movie') ||
    pathname.startsWith('/movie/')
  );
}

function handleTmdb(request, response, url, sharedMappings) {
  if (request.method !== 'GET') {
    rejectUnexpected(response, null, null, 'tmdb-method');
    return;
  }

  const shared = sharedMappings.find((mapping) =>
    matchesSharedMapping(mapping, url, request.method),
  );
  if (shared) {
    sendJson(response, shared.status, shared.body);
    return;
  }

  if (url.pathname.startsWith('/find')) {
    sendJson(response, 200, { movie_results: [] });
    return;
  }

  if (url.pathname.startsWith('/search/movie')) {
    sendJson(response, 200, {
      page: 1,
      results: [],
      total_pages: 1,
      total_results: 0,
    });
    return;
  }

  sendJson(response, 404, {
    success: false,
    status_code: 34,
    status_message: 'The resource you requested could not be found.',
  });
}

async function handleEmbed(request, response, url) {
  const body = await readBody(request);
  const model = typeof body.model === 'string' ? body.model : 'all-minilm';
  const shared = loadSharedMappings('ollama', { model }).find((mapping) =>
    matchesSharedMapping(mapping, url, request.method),
  );
  if (!shared) {
    throw new Error('Missing shared /api/embed mapping');
  }

  const vector = shared.body.embeddings?.[0];
  if (!Array.isArray(vector)) {
    throw new Error('Shared /api/embed body has no embedding vector');
  }

  const inputs = Array.isArray(body.input) ? body.input : [body.input];
  sendJson(response, shared.status, {
    ...shared.body,
    embeddings: inputs.map(() => vector),
  });
}

async function handleControl(request, response, url, fixture) {
  const responses = fixture.responses;
  const action = url.pathname.slice(CONTROL_PREFIX.length);

  if (request.method === 'GET' && action === 'health') {
    sendJson(response, 200, { ready: true });
    return;
  }

  if (request.method === 'GET' && action === 'status') {
    sendJson(response, 200, {
      ready: true,
      armed: arms,
      held: [...held.values()].map((record) => ({
        id: record.id,
        title: record.title,
        year: record.year,
      })),
      unexpectedRequests,
      subtitleProviderRequests,
    });
    return;
  }

  if (request.method === 'POST' && action === 'arm') {
    const body = await readBody(request);
    if (typeof body.title !== 'string' || body.title.length === 0) {
      throw new Error('arm requires a title');
    }

    if (arms.some((arm) => same(arm.title, body.title))) {
      sendJson(response, 409, { error: 'title is already armed' });
      return;
    }

    arms.push({ title: body.title, year: body.year ?? null });
    log('provider-arm', { title: body.title, year: body.year ?? null });
    sendJson(response, 200, { armed: { title: body.title, year: body.year ?? null } });
    return;
  }

  if (request.method === 'POST' && action === 'release') {
    const body = await readBody(request);
    const released = releaseHeld(responses, body.title);
    clearArms(body.title);
    await drainHolds();
    sendJson(response, 200, { released, remaining: held.size });
    return;
  }

  if (request.method === 'POST' && action === 'release-all') {
    const released = releaseHeld(responses);
    clearArms();
    await drainHolds();
    sendJson(response, 200, { released, remaining: held.size });
    return;
  }

  if (request.method === 'POST' && action === 'drain') {
    await drainHolds();
    sendJson(response, 200, { remaining: held.size });
    return;
  }

  sendJson(response, 404, { error: 'unknown control action' });
}

function recordSubtitleRequest(request, url, outcome) {
  const entry = {
    method: request.method,
    path: url.pathname,
    query: Object.fromEntries(url.searchParams.entries()),
    outcome,
    at: now(),
  };
  subtitleProviderRequests.push(entry);
  log('subtitle-provider-request', entry);
  return entry;
}

// OpenSubtitles emulation. Shapes and rules follow specs/DEV-525/provider-contract.md.

// Lowercases ASCII letters outside %XX escapes. Escapes stay byte-for-byte, which keeps
// observed rows such as "%3A" and "%2B" unredirected (contract section 2).
const PERCENT_ESCAPE_OR_LETTERS = /%[0-9A-Fa-f]{2}|[A-Za-z]+/g;

function isPureAscii(text) {
  return [...text].every((character) => character.codePointAt(0) < 0x80);
}

function percentDecode(value) {
  try {
    return decodeURIComponent(value);
  } catch {
    return null;
  }
}

function lowerOutsideEscapes(value) {
  return value.replace(PERCENT_ESCAPE_OR_LETTERS, (match) =>
    match.startsWith('%') ? match : match.toLowerCase(),
  );
}

function canonicalValue(value) {
  const decoded = percentDecode(value);
  const lowered = decoded !== null && isPureAscii(decoded) ? lowerOutsideEscapes(value) : value;
  return lowered.replaceAll('%20', '+');
}

function compareNames(left, right) {
  if (left.name === right.name) {
    return 0;
  }
  return left.name < right.name ? -1 : 1;
}

// Canonical form of a raw query string (the text after "?" in req.url).
export function canonicalSubtitleQuery(rawQuery) {
  return rawQuery
    .split('&')
    .filter((pair) => pair.length > 0)
    .map((pair) => {
      const equals = pair.indexOf('=');
      const name = (equals < 0 ? pair : pair.slice(0, equals)).toLowerCase();
      const text = equals < 0 ? name : `${name}=${canonicalValue(pair.slice(equals + 1))}`;
      return { name, text };
    })
    .sort(compareNames)
    .map((entry) => entry.text)
    .join('&');
}

function rawQueryOf(requestUrl) {
  const index = (requestUrl ?? '').indexOf('?');
  return index < 0 ? '' : requestUrl.slice(index + 1);
}

function sendApi(response, statusCode, payload) {
  if (response.writableEnded || response.destroyed) {
    return;
  }

  const body = JSON.stringify(payload);
  response.writeHead(statusCode, {
    'content-type': 'application/json',
    'content-length': Buffer.byteLength(body),
    ...API_RATE_LIMIT_HEADERS,
  });
  response.end(body);
}

function sendCanonicalRedirect(response, canonical) {
  const body =
    '<!DOCTYPE html>\n<html><head><title>301 Moved Permanently</title></head>' +
    '<body><h1>301 Moved Permanently</h1></body></html>\n';
  response.writeHead(301, {
    Location: `${SEARCH_PATH}?${canonical}`,
    'X-OS-Rule': 'canonical',
    'X-Canonical': '1',
    'content-type': 'text/html',
    'content-length': Buffer.byteLength(body),
  });
  response.end(body);
}

// The real /download answers 503 with this HTML page when the request lacks Accept: application/json.
function sendServiceUnavailablePage(response) {
  const body =
    '<!DOCTYPE html>\n<html><head><title>Error 503 - OpenSubtitles.com</title></head>' +
    '<body><h1>Error 503</h1></body></html>\n';
  response.writeHead(503, {
    server: 'cloudflare',
    'content-type': 'text/html',
    'content-length': Buffer.byteLength(body),
  });
  response.end(body);
}

function acceptsJson(request) {
  return (request.headers.accept ?? '').toLowerCase().includes('application/json');
}

// The key itself is never logged; only the outcome label and the reason are recorded.
function apiAuthFailure(request) {
  if (!request.headers['user-agent']) {
    return {
      reason: 'subtitle-user-agent-missing',
      outcome: 'auth-user-agent-missing',
      body: { error: 'User agent required' },
    };
  }

  if (subtitleApiKey.length === 0 || request.headers['api-key'] !== subtitleApiKey) {
    return {
      reason: 'subtitle-api-key-rejected',
      outcome: 'auth-api-key-rejected',
      body: { message: 'You cannot consume this service' },
    };
  }

  return null;
}

function yearFrom(release) {
  const match = /\b(?:19|20)\d{2}\b/.exec(release);
  return match ? Number(match[0]) : null;
}

function searchEntry(entry) {
  const fileId = entry.fileId;
  return {
    id: String(fileId),
    type: 'subtitle',
    attributes: {
      subtitle_id: String(fileId),
      language: entry.language,
      download_count: entry.downloadCount,
      hd: entry.hd,
      fps: entry.fps,
      release: entry.release,
      feature_details: {
        feature_type: entry.featureType,
        title: entry.title,
        year: yearFrom(entry.release),
      },
      url: `https://www.opensubtitles.com/en/subtitles/${fileId}`,
      files: [{ file_id: fileId, cd_number: 1, file_name: `${entry.release}.srt` }],
      ...(entry.movieHashMatch ? { moviehash_match: true } : {}),
    },
  };
}

// DEV-595 SMOKE-001: the dedicated moviehash request answers with explicit markers, including
// one file id that the broad title search also returns.
function hashSearchEntries(subtitle) {
  const extras = subtitle.additionalCandidates ?? [];
  if (extras.length < 2) {
    return [];
  }

  return [subtitle, extras[1]].map((entry) =>
    searchEntry({
      fileId: entry.fileId,
      language: subtitle.language,
      downloadCount: entry.downloadCount,
      hd: true,
      fps: 23.976,
      release: entry.release,
      featureType: 'Movie',
      title: subtitle.movieTitle,
      movieHashMatch: true,
    }),
  );
}

// The Movie entry keeps the release the E2E spec expects. The Episode entry is a decoy
// that the real title search also returns.
function searchEntries(subtitle) {
  return [
    searchEntry({
      fileId: subtitle.fileId,
      language: subtitle.language,
      downloadCount: subtitle.downloadCount,
      hd: true,
      fps: 23.976,
      release: subtitle.release,
      featureType: 'Movie',
      title: subtitle.movieTitle,
    }),
    searchEntry({
      fileId: subtitle.fileId + 1,
      language: subtitle.language,
      downloadCount: 77,
      hd: false,
      fps: 25,
      release: `${subtitle.movieTitle} S01E01 720p DEV525-EPISODE-DECOY`,
      featureType: 'Episode',
      title: subtitle.movieTitle,
    }),
    ...extraSearchEntries(subtitle),
  ];
}

// DEV-552 batch fixture: additional Movie candidates for the same movie and language.
function extraSearchEntries(subtitle) {
  return (subtitle.additionalCandidates ?? []).map((entry) =>
    searchEntry({
      fileId: entry.fileId,
      language: subtitle.language,
      downloadCount: entry.downloadCount,
      hd: true,
      fps: 24,
      release: entry.release,
      featureType: 'Movie',
      title: subtitle.movieTitle,
    }),
  );
}

function withExtraCandidates(body, subtitle, type) {
  const extras = extraSearchEntries(subtitle).filter(
    (entry) => type !== 'movie' || entry.attributes.feature_details.feature_type === 'Movie',
  );
  if (extras.length === 0) return body;
  return {
    ...body,
    data: [...body.data, ...extras],
    total_count: body.total_count + extras.length,
    total_pages: 1,
  };
}

function emptySearchBody() {
  return { total_pages: 0, total_count: 0, per_page: 50, page: 1, data: [] };
}

function subtitleSearchBody(subtitle, type) {
  const entries = searchEntries(subtitle).filter(
    (entry) => type !== 'movie' || entry.attributes.feature_details.feature_type === 'Movie',
  );
  return {
    total_pages: entries.length > 0 ? 1 : 0,
    total_count: entries.length,
    per_page: 50,
    page: 1,
    data: entries,
  };
}

function subtitleDownloadToken(subtitle) {
  return `e2e-token-${subtitle.fileId}`;
}

function subtitleDownloadName(subtitle) {
  const slug = subtitle.release
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
  return `${slug}.srt`;
}

function subtitleLinkPath(subtitle) {
  return `${SUBTITLE_DOWNLOAD_PREFIX}${subtitleDownloadToken(subtitle)}/subfile/${subtitleDownloadName(subtitle)}`;
}

// The link lives on another authority (localhost) than the API BaseUrl (127.0.0.1),
// matching the real www host, and the adapter therefore sends no Api-Key to it.
function subtitleDownloadLink(subtitle) {
  return `https://${LINK_HOST}:${LINK_PORT}${subtitleLinkPath(subtitle)}`;
}

function subtitleDownloadBody(subtitle) {
  return {
    link: subtitleDownloadLink(subtitle),
    file_name: `${subtitle.release}.srt`,
    requests: 1,
    remaining: 99,
    message: 'You have 99 downloads remaining of your 100 daily allowance.',
    reset_time: '17 hours and 9 minutes',
    reset_time_utc: new Date(Date.now() + SUBTITLE_RESET_AFTER_MS).toISOString(),
    uk: 'x',
    uid: 1,
    ts: 1,
  };
}

function subtitleBodyValues(subtitle) {
  return {
    fileId: subtitle.fileId,
    decoyFileId: subtitle.fileId + 1,
    language: subtitle.language,
    downloadCount: subtitle.downloadCount,
    year: yearFrom(subtitle.release) ?? 0,
    movieTitle: subtitle.movieTitle,
    release: subtitle.release,
    linkHost: LINK_HOST,
    tlsPort: LINK_PORT,
    token: subtitleDownloadToken(subtitle),
    fileName: subtitleDownloadName(subtitle),
    resetTimeUtc: new Date(Date.now() + SUBTITLE_RESET_AFTER_MS).toISOString(),
  };
}

function filterSharedSearchBody(body, type) {
  if (type !== 'movie') {
    return body;
  }

  const data = body.data.filter(
    (entry) => entry.attributes.feature_details.feature_type === 'Movie',
  );
  return {
    ...body,
    data,
    total_count: data.length,
    total_pages: data.length > 0 ? 1 : 0,
  };
}

function handleSubtitleSearch(request, response, url, subtitle, sharedMappings, apiPath) {
  const languages = (url.searchParams.get('languages') ?? '')
    .split(',')
    .map((language) => language.trim().toLowerCase())
    .filter(Boolean);
  const query = url.searchParams.get('query');
  const movieHash = url.searchParams.get('moviehash');

  if (!languages.includes(subtitle.language)) {
    recordSubtitleRequest(request, url, 'search-unexpected-language');
    recordUnexpected(null, null, 'subtitle-search-language');
    sendApi(response, 200, emptySearchBody());
    return;
  }

  if (movieHash && !query) {
    const marked = hashSearchEntries(subtitle);
    if (marked.length === 0) {
      recordSubtitleRequest(request, url, 'search-hash-empty');
      sendApi(response, 200, emptySearchBody());
      return;
    }

    recordSubtitleRequest(request, url, 'search-hash-candidates');
    sendApi(response, 200, {
      total_pages: 1,
      total_count: marked.length,
      per_page: 50,
      page: 1,
      data: marked,
    });
    return;
  }

  if (query && query.toLowerCase().includes(subtitle.movieTitle.toLowerCase())) {
    const shared = sharedMappings.find((mapping) =>
      matchesSharedMapping(mapping, url, request.method, apiPath),
    );
    if (shared) {
      recordSubtitleRequest(request, url, 'search-candidates-returned');
      sendApi(
        response,
        shared.status,
        withExtraCandidates(
          filterSharedSearchBody(shared.body, url.searchParams.get('type')),
          subtitle,
          url.searchParams.get('type'),
        ),
      );
      return;
    }

    recordSubtitleRequest(request, url, 'search-candidates-returned');
    sendApi(response, 200, subtitleSearchBody(subtitle, url.searchParams.get('type')));
    return;
  }

  recordSubtitleRequest(request, url, 'search-no-candidates');
  sendApi(response, 200, emptySearchBody());
}

async function handleSubtitleDownload(request, response, url, subtitle, sharedMappings, apiPath) {
  if (request.method !== 'POST') {
    recordSubtitleRequest(request, url, 'download-method-rejected');
    sendJson(response, 405, { status: 405, error: 'Method Not Allowed' });
    return;
  }

  if (!acceptsJson(request)) {
    recordSubtitleRequest(request, url, 'download-missing-json-accept');
    recordUnexpected(null, null, 'subtitle-download-accept');
    sendServiceUnavailablePage(response);
    return;
  }

  const body = await readBody(request);
  const candidate = [subtitle, ...(subtitle.additionalCandidates ?? [])].find(
    (entry) => Number(entry.fileId) === Number(body.file_id),
  );
  if (!candidate) {
    recordSubtitleRequest(request, url, 'download-unknown-file-id');
    recordUnexpected(null, null, 'subtitle-download-file-id');
    sendJson(response, 406, { message: 'Invalid file_id' });
    return;
  }

  const shared =
    candidate === subtitle
      ? sharedMappings.find((mapping) =>
          matchesSharedMapping(mapping, url, request.method, apiPath),
        )
      : null;
  if (shared) {
    recordSubtitleRequest(request, url, 'download-accepted');
    sendApi(response, shared.status, shared.body);
    return;
  }

  recordSubtitleRequest(request, url, 'download-accepted');
  sendApi(response, 200, subtitleDownloadBody(candidate));
}

function handleSubtitleLink(request, response, url, subtitle) {
  log('subtitle-download-link-served', { host: LINK_HOST, port: LINK_PORT, path: url.pathname });
  if (request.method !== 'GET') {
    recordSubtitleRequest(request, url, 'download-payload-method-rejected');
    sendJson(response, 405, { status: 405, error: 'Method Not Allowed' });
    return;
  }

  recordSubtitleRequest(request, url, 'download-payload-served');
  // write() before end() so no Content-Length is set, as on the real link.
  response.writeHead(200, {
    'content-type': 'text/plain',
    'content-disposition': 'attachment',
  });
  response.write(subtitle.srt);
  response.end();
}

async function handleSubtitleProvider(request, response, url, subtitle) {
  if (!subtitle) {
    recordUnexpected(null, null, 'subtitle-provider-not-configured');
    sendJson(response, 500, { status: 500, error: 'Subtitle provider fixture is not configured' });
    return;
  }

  const linked = [subtitle, ...(subtitle.additionalCandidates ?? [])].find(
    (entry) => url.pathname === subtitleLinkPath(entry),
  );
  if (linked) {
    handleSubtitleLink(request, response, url, linked);
    return;
  }

  const apiPath =
    url.pathname.length > 1 && url.pathname.endsWith('/')
      ? url.pathname.slice(0, -1)
      : url.pathname;

  if (apiPath === SEARCH_PATH && request.method === 'GET') {
    const rawQuery = rawQueryOf(request.url);
    const canonical = canonicalSubtitleQuery(rawQuery);
    if (canonical !== rawQuery) {
      recordSubtitleRequest(request, url, 'search-canonical-redirect');
      sendCanonicalRedirect(response, canonical);
      return;
    }
  }

  const sharedMappings = loadSharedMappings('opensubtitles', subtitleBodyValues(subtitle));

  if (apiPath === SEARCH_PATH || apiPath === DOWNLOAD_PATH) {
    const failure = apiAuthFailure(request);
    if (failure) {
      recordSubtitleRequest(request, url, failure.outcome);
      recordUnexpected(null, null, failure.reason);
      sendJson(response, 403, failure.body);
      return;
    }
  }

  if (apiPath === SEARCH_PATH) {
    if (request.method !== 'GET') {
      recordSubtitleRequest(request, url, 'search-method-rejected');
      sendApi(response, 404, { status: 404, error: 'Not Found' });
      return;
    }

    handleSubtitleSearch(request, response, url, subtitle, sharedMappings, apiPath);
    return;
  }

  if (apiPath === DOWNLOAD_PATH) {
    await handleSubtitleDownload(request, response, url, subtitle, sharedMappings, apiPath);
    return;
  }

  recordSubtitleRequest(request, url, 'unexpected-request');
  recordUnexpected(null, null, 'subtitle-request-path');
  sendJson(response, 404, { status: 404, error: 'Not Found' });
}

function isSubtitlePath(pathname) {
  return (
    pathname === SEARCH_PATH ||
    pathname === DOWNLOAD_PATH ||
    pathname.startsWith(SUBTITLE_DOWNLOAD_PREFIX)
  );
}

function createDispatchHandler(fixture, sharedMappings, tmdbMappings, baseUrl) {
  return (request, response) => {
    const url = new URL(request.url ?? '/', baseUrl);
    const handler = url.pathname.startsWith(CONTROL_PREFIX)
      ? handleControl(request, response, url, fixture)
      : url.pathname === '/api/embed' && request.method === 'POST'
        ? handleEmbed(request, response, url)
        : isTmdbPath(url.pathname)
          ? handleTmdb(request, response, url, tmdbMappings)
          : isSubtitlePath(url.pathname)
            ? handleSubtitleProvider(request, response, url, fixture.subtitleProvider)
            : handleProvider(request, response, url, fixture.responses, sharedMappings);

    Promise.resolve(handler).catch((error) => {
      log('request-error', { message: error.message });
      sendJson(response, 500, { error: error.message });
    });
  };
}

function serve() {
  if (FAKE_SETTINGS_FILE) {
    runFakePreflight();
  }

  const fixture =
    FAKE_SETTINGS_FILE || FAKE_MODE
      ? { responses: [], subtitleProvider: FAKE_SUBTITLE_PROVIDER }
      : loadFixture();
  const sharedMappings = loadSharedMappings('omdb');
  const tmdbMappings = loadSharedMappings('tmdb');
  const server = createServer(
    createDispatchHandler(fixture, sharedMappings, tmdbMappings, `http://${HOST}:${PORT}`),
  );

  server.requestTimeout = 0;
  server.headersTimeout = 0;
  server.listen(PORT, HOST, () => {
    log('stub-listening', { host: HOST, port: PORT });
  });

  const tlsServer = serveSubtitleProvider(fixture, sharedMappings, tmdbMappings);

  const stop = () => {
    tlsServer?.close();
    server.close(() => process.exit(0));
  };
  process.on('SIGTERM', stop);
  process.on('SIGINT', stop);
}

function serveSubtitleProvider(fixture, sharedMappings, tmdbMappings) {
  if (!fixture.subtitleProvider || !TLS_CERT_FILE || !TLS_KEY_FILE) {
    return null;
  }

  const server = createHttpsServer(
    { cert: readFileSync(TLS_CERT_FILE), key: readFileSync(TLS_KEY_FILE) },
    createDispatchHandler(fixture, sharedMappings, tmdbMappings, `https://${HOST}:${TLS_PORT}`),
  );

  server.requestTimeout = 0;
  server.headersTimeout = 0;
  server.listen(TLS_PORT, HOST, () => {
    log('subtitle-provider-listening', { host: HOST, port: TLS_PORT });
  });
  return server;
}

function controlRequest(action, payload) {
  const method = action === 'health' || action === 'status' ? 'GET' : 'POST';
  const body = method === 'POST' ? JSON.stringify(payload ?? {}) : undefined;

  return new Promise((resolve, reject) => {
    const request = httpRequest(
      {
        host: CONTROL_HOST,
        port: PORT,
        path: `${CONTROL_PREFIX}${action}`,
        method,
        timeout: WAIT_BUDGET_MS,
        headers: body
          ? { 'content-type': 'application/json', 'content-length': Buffer.byteLength(body) }
          : undefined,
      },
      (response) => {
        let text = '';
        response.setEncoding('utf8');
        response.on('data', (chunk) => {
          text += chunk;
        });
        response.on('end', () => {
          resolve({ statusCode: response.statusCode ?? 0, text });
        });
      },
    );

    request.on('timeout', () => request.destroy(new Error('control request timed out')));
    request.on('error', reject);
    if (body) {
      request.write(body);
    }
    request.end();
  });
}

async function control(action, args) {
  const payload = {};
  if (action === 'arm') {
    payload.title = args[0];
    payload.year = args[1] ?? null;
  }
  if (action === 'release' && args[0]) {
    payload.title = args[0];
  }

  const result = await controlRequest(action, payload);
  process.stdout.write(`${result.text}\n`);
  if (result.statusCode >= 400) {
    process.exitCode = 1;
  }
}

const mode = process.argv[2] ?? 'serve';

if (!IS_MAIN) {
  // Imported by subtitle-canonical.selfcheck.mjs: expose helpers only, start nothing.
} else if (mode === 'serve') {
  serve();
} else if (mode === 'control') {
  const action = process.argv[3] ?? 'status';
  control(action, process.argv.slice(4)).catch((error) => {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = 1;
  });
} else if (mode === 'health') {
  controlRequest('health')
    .then((result) => {
      process.exitCode = result.statusCode === 200 ? 0 : 1;
    })
    .catch(() => {
      process.exitCode = 1;
    });
} else if (mode === 'preflight') {
  try {
    runFakePreflight();
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = 1;
  }
} else if (mode === 'ready') {
  try {
    runFakePreflight();
  } catch (error) {
    process.stderr.write(`${error.message}\n`);
    process.exitCode = 1;
  }
  if (process.exitCode === 0) {
    controlRequest('health')
      .then((result) => {
        process.exitCode = result.statusCode === 200 ? 0 : 1;
      })
      .catch(() => {
        process.exitCode = 1;
      });
  }
} else {
  process.stderr.write(`unknown stub mode: ${mode}\n`);
  process.exitCode = 2;
}
