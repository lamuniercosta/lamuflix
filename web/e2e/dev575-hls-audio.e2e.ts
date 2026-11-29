import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import type { components } from '../src/api/types';

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  hlsFixtures: {
    title: string;
    codec: string;
    subtitleText: string | null;
    relativePath: string;
  }[];
}

type BrowseResponse = components['schemas']['BrowseMoviesResponse'];
type ProblemDetails = components['schemas']['ProblemDetails'];
type ProbeWindow = Window & { __dev575Energy?: number; __dev575AnalyserReady?: boolean };

interface MediaState {
  currentTime: number;
  duration: number;
  paused: boolean;
  audioBytes: number;
  audioEnergy: number;
  frames: number;
}

interface MediaDiagnostics {
  readyState: number;
  networkState: number;
  errorCode: number | null;
  errorMessage: string | null;
  currentSrc: string;
  buffered: { start: number; end: number }[];
}

// Page console output and uncaught page errors, kept so a media timeout can report them.
const pageLog: string[] = [];

function loadContext(): E2EContext {
  const file = process.env.E2E_CONTEXT_FILE;
  if (!file) {
    throw new Error('E2E_CONTEXT_FILE is required; run this spec through npm run e2e');
  }

  return JSON.parse(readFileSync(file, 'utf8')) as E2EContext;
}

// E2E_CONTEXT_FILE is written by e2e/run.mjs for each Compose run.
const context = loadContext();

const evidenceDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '.runtime/evidence');
const evidenceFile = path.join(evidenceDir, 'dev575-ac12.json');
const records: Record<string, unknown>[] = [];

test.afterAll(() => {
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(
    evidenceFile,
    `${JSON.stringify({ baseURL: context.baseURL, records }, null, 2)}\n`,
  );
});

function fixtureFor(codec: string) {
  const fixture = context.hlsFixtures.find((entry) => entry.codec === codec);
  expect(fixture, `the Compose library must seed a ${codec} AC12 fixture`).toBeDefined();
  return fixture!;
}

async function movieIdFor(request: APIRequestContext, title: string): Promise<number> {
  const response = await request.get(
    `${context.baseURL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=100`,
  );
  expect(response.ok()).toBe(true);
  const browse = (await response.json()) as BrowseResponse;
  const movie = browse.items.find((item) => item.title === title);
  expect(movie, `seeded movie ${title} is browsable`).toBeDefined();
  return Number(movie!.id);
}

function playerVideo(page: Page) {
  return page.getByRole('region', { name: /^Movie player: / }).locator('video');
}

async function probe(page: Page): Promise<MediaState> {
  return playerVideo(page).evaluate((element) => {
    const video = element as HTMLVideoElement & { webkitAudioDecodedByteCount?: number };
    const browser = window as ProbeWindow;
    const quality = video.getVideoPlaybackQuality?.();
    return {
      currentTime: video.currentTime,
      duration: video.duration,
      paused: video.paused,
      audioBytes: Number(video.webkitAudioDecodedByteCount ?? 0),
      audioEnergy: Number(browser.__dev575Energy ?? 0),
      frames: Number(quality?.totalVideoFrames ?? 0),
    };
  });
}

async function mediaDiagnostics(page: Page): Promise<MediaDiagnostics | string> {
  try {
    return await playerVideo(page).evaluate((element) => {
      const video = element as HTMLVideoElement;
      const buffered = Array.from({ length: video.buffered.length }, (_, index) => ({
        start: video.buffered.start(index),
        end: video.buffered.end(index),
      }));
      return {
        readyState: video.readyState,
        networkState: video.networkState,
        errorCode: video.error?.code ?? null,
        errorMessage: video.error?.message ?? null,
        currentSrc: video.currentSrc,
        buffered,
      };
    });
  } catch (error) {
    return `diagnostics unavailable: ${String(error)}`;
  }
}

function attachPageLog(page: Page): void {
  page.on('console', (message) => {
    if (message.type() === 'error' || message.type() === 'warning') {
      pageLog.push(`console.${message.type()}: ${message.text()}`);
    }
  });
  page.on('pageerror', (error) => {
    pageLog.push(`pageerror: ${error.message}`);
  });
}

async function withMediaDiagnostics<T>(
  page: Page,
  label: string,
  action: () => Promise<T>,
): Promise<T> {
  try {
    return await action();
  } catch (error) {
    const diagnostics = await mediaDiagnostics(page);
    const lines = [
      `${label} timed out`,
      `video: ${JSON.stringify(diagnostics)}`,
      `page log (${String(pageLog.length)} entries):`,
      ...pageLog.slice(-40),
    ];
    throw new Error([...lines, error instanceof Error ? error.message : String(error)].join('\n'), {
      cause: error,
    });
  }
}

async function installAudioAnalyser(page: Page): Promise<void> {
  await playerVideo(page).evaluate((element) => {
    const browser = window as ProbeWindow;
    if (browser.__dev575AnalyserReady) {
      return;
    }

    browser.__dev575Energy = 0;
    browser.__dev575AnalyserReady = true;
    const context = new AudioContext();
    const source = context.createMediaElementSource(element as HTMLVideoElement);
    const analyser = context.createAnalyser();
    analyser.fftSize = 512;
    source.connect(analyser);
    analyser.connect(context.destination);
    const samples = new Uint8Array(analyser.frequencyBinCount);
    const tick = () => {
      analyser.getByteFrequencyData(samples);
      for (const sample of samples) {
        browser.__dev575Energy = (browser.__dev575Energy ?? 0) + sample;
      }
      requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
}

async function startPlayback(page: Page): Promise<void> {
  const video = playerVideo(page);
  const region = page.getByRole('region', { name: /^Movie player: / });
  await expect(video).toBeVisible({ timeout: context.waitBudgetMs });
  await expect
    .poll(
      async () => {
        if (await video.evaluate((element) => (element as HTMLVideoElement).paused)) {
          const play = region.getByRole('button', {
            name: /^play$/i,
          });
          if (await play.isVisible()) {
            await play.click();
          } else {
            await region.hover();
          }
        }
        return video.evaluate((element) => (element as HTMLVideoElement).paused);
      },
      { timeout: context.waitBudgetMs },
    )
    .toBe(false);
}

async function openPlayer(page: Page, request: APIRequestContext, title: string): Promise<number> {
  attachPageLog(page);
  const movieId = await movieIdFor(request, title);
  await page.goto(`${context.baseURL}/movies/${String(movieId)}`);
  await page
    .locator('.details-actions')
    .getByRole('button', { name: `Play ${title} in browser` })
    .click();
  await expect(page.getByRole('region', { name: /^Movie player: / })).toBeVisible({
    timeout: context.waitBudgetMs,
  });
  await startPlayback(page);
  await installAudioAnalyser(page);
  return movieId;
}

async function enableSubtitleTrack(page: Page, title: string): Promise<void> {
  const region = page.getByRole('region', { name: /^Movie player: / });
  await region.getByRole('button', { name: 'Subtitles' }).click();
  const group = region.getByRole('radiogroup', { name: `Subtitles for ${title}` });
  await expect(group).toBeVisible({ timeout: context.waitBudgetMs });
  const labels = await group
    .getByRole('radio')
    .evaluateAll((elements) => elements.map((element) => element.getAttribute('aria-label') ?? ''));
  const label = labels.find((name) => name.length > 0 && name !== 'Off');
  expect(label, `a served subtitle track is selectable for ${title}`).toBeDefined();
  await group.getByRole('radio', { name: label!, exact: true }).click();
}

async function assertDecodedMedia(page: Page): Promise<MediaState> {
  await withMediaDiagnostics(page, 'duration > 25s', () =>
    expect.poll(async () => (await probe(page)).duration, { timeout: 10_000 }).toBeGreaterThan(25),
  );
  await withMediaDiagnostics(page, 'audio decoding', () =>
    expect
      .poll(
        async () => {
          const state = await probe(page);
          return Math.max(state.audioBytes, state.audioEnergy);
        },
        { timeout: 10_000 },
      )
      .toBeGreaterThan(0),
  );
  await withMediaDiagnostics(page, 'video frames decoded', () =>
    expect.poll(async () => (await probe(page)).frames, { timeout: 10_000 }).toBeGreaterThan(0),
  );
  return probe(page);
}

async function assertSeekWithinFiveSeconds(page: Page, target: number): Promise<number> {
  const started = Date.now();
  await playerVideo(page).evaluate((element, position) => {
    (element as HTMLVideoElement).currentTime = position;
  }, target);
  await expect
    .poll(async () => (await probe(page)).currentTime, { timeout: 5_000 })
    .toBeGreaterThan(target - 0.5);
  return Date.now() - started;
}

async function assertThreeJoins(page: Page): Promise<number[]> {
  const joinTimes: number[] = [];
  for (const join of [8, 16, 24]) {
    const started = Date.now();
    await playerVideo(page).evaluate((element, position) => {
      (element as HTMLVideoElement).currentTime = position - 0.8;
    }, join);
    await expect
      .poll(async () => (await probe(page)).currentTime, { timeout: 5_000 })
      .toBeGreaterThan(join + 0.2);
    joinTimes.push(Date.now() - started);
  }
  return joinTimes;
}

test.describe('DEV-575 AC12 HLS audio through the Compose player', () => {
  test('AC12 (DEV-575) AC3 decodes audio and video, seeks, shows subtitles and crosses three joins', async ({
    page,
    request,
    browser,
  }) => {
    test.skip(!context.hlsFixtures?.length, 'the Compose context has no DEV-575 HLS fixtures');
    test.setTimeout(context.waitBudgetMs);
    const fixture = fixtureFor('ac3');
    const media: { url: string; status: number; authorization: string | null }[] = [];
    page.on('response', (response) => {
      if (response.url().includes('/stream/')) {
        media.push({
          url: response.url(),
          status: response.status(),
          authorization: response.request().headers().authorization ?? null,
        });
      }
    });
    const movieId = await openPlayer(page, request, fixture.title);

    const initial = await assertDecodedMedia(page);
    if (fixture.subtitleText) {
      await enableSubtitleTrack(page, fixture.title);
      await expect(
        page.getByTestId('caption-box').filter({ hasText: fixture.subtitleText }),
      ).toBeVisible({ timeout: 20_000 });
    }
    const seekMs = await assertSeekWithinFiveSeconds(page, 12);
    const region = page.getByRole('region', { name: /^Movie player: / });
    await region.focus();
    const beforeKey = (await probe(page)).currentTime;
    await page.keyboard.press('ArrowRight');
    await expect
      .poll(async () => (await probe(page)).currentTime, { timeout: 5_000 })
      .toBeGreaterThan(beforeKey + 8);
    const joinMs = await assertThreeJoins(page);
    const final = await probe(page);
    const playlist = await request.get(
      `${context.baseURL}/api/movies/${String(movieId)}/stream/hls/index.m3u8`,
    );

    recordEvidence({
      smoke: 'AC12',
      codec: fixture.codec,
      browser: browser.version(),
      movieId,
      initial,
      final,
      seekMs,
      joinMs,
      media,
      playlistStatus: playlist.status(),
    });

    expect(playlist.status(), 'ambient same-origin playlist discovery is authorized').toBe(200);
    expect(
      media.length,
      'playlist, init and segments were served through the player',
    ).toBeGreaterThan(0);
    expect(
      media.every((entry) => new URL(entry.url).origin === new URL(context.baseURL).origin),
      'every media request is same-origin',
    ).toBe(true);
    expect(
      media.every((entry) => entry.authorization === null),
      'no credential header is sent',
    ).toBe(true);
    expect(media.every((entry) => entry.status === 200 || entry.status === 206)).toBe(true);
    expect(final.audioBytes > 0 || final.audioEnergy > 0, 'audio kept decoding across joins').toBe(
      true,
    );
    expect(final.frames, 'video kept decoding across joins').toBeGreaterThan(initial.frames);
    expect(Math.max(...joinMs), 'every join settled within the AC2 bar').toBeLessThan(5_000);
  });

  test('AC12 (DEV-575) DTS decodes audio and video and crosses three joins', async ({
    page,
    request,
    browser,
  }) => {
    test.skip(!context.hlsFixtures?.length, 'the Compose context has no DEV-575 HLS fixtures');
    test.setTimeout(context.waitBudgetMs);
    const fixture = fixtureFor('dts');
    const movieId = await openPlayer(page, request, fixture.title);
    const initial = await assertDecodedMedia(page);
    const joinMs = await assertThreeJoins(page);
    const final = await probe(page);

    recordEvidence({
      smoke: 'AC12',
      codec: fixture.codec,
      browser: browser.version(),
      movieId,
      initial,
      final,
      joinMs,
    });

    expect(final.audioBytes > 0 || final.audioEnergy > 0).toBe(true);
    expect(final.frames).toBeGreaterThan(initial.frames);
    expect(Math.max(...joinMs)).toBeLessThan(5_000);
  });

  test('AC12 (DEV-575) AAC stays on the direct path and never imports hls.js', async ({
    page,
    request,
    browser,
  }) => {
    test.skip(!context.hlsFixtures?.length, 'the Compose context has no DEV-575 HLS fixtures');
    test.setTimeout(context.waitBudgetMs);
    const fixture = fixtureFor('aac');
    const movieId = await movieIdFor(request, fixture.title);
    const playlist = await request.get(
      `${context.baseURL}/api/movies/${String(movieId)}/stream/hls/index.m3u8`,
    );
    expect(playlist.status()).toBe(409);
    const problem = (await playlist.json()) as ProblemDetails;
    expect(problem.type).toBe('/problems/stream-direct-play');
    expect(problem.status).toBe(409);

    await openPlayer(page, request, fixture.title);
    const state = await assertDecodedMedia(page);
    const resources = await page.evaluate(() =>
      performance.getEntriesByType('resource').map((entry) => {
        const resource = entry as PerformanceResourceTiming;
        return { name: resource.name, initiator: resource.initiatorType };
      }),
    );
    recordEvidence({
      smoke: 'AC12-direct',
      codec: fixture.codec,
      browser: browser.version(),
      movieId,
      state,
      problemType: problem.type,
      hlsScriptResources: resources
        .filter((resource) => resource.initiator === 'script' && resource.name.includes('hls'))
        .map((resource) => resource.name),
    });

    expect(
      resources.some(
        (resource) => resource.initiator === 'script' && resource.name.includes('hls'),
      ),
      'hls.js is not loaded on direct play',
    ).toBe(false);
  });
});

function recordEvidence(entry: Record<string, unknown>): void {
  records.push(entry);
}
