import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { expect, test, type APIRequestContext, type Page, type Response } from '@playwright/test';
import type { components } from '../src/api/types';

type BrowseResponse = components['schemas']['BrowseMoviesResponse'];
type SubtitleDownloadResponse = components['schemas']['SubtitleDownloadResponse'];

interface ExtraCandidateFixture {
  fileId: number;
  release: string;
  downloadCount: number;
  cueText: string;
}

interface ProviderFixture {
  movieTitle: string;
  language: string;
  fileId: number;
  release: string;
  downloadCount: number;
  cueText: string;
  additionalCandidates: ExtraCandidateFixture[];
}

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  runtimeDir: string;
  subtitleProvider: ProviderFixture;
}

function loadContext(): E2EContext {
  if (!process.env.E2E_CONTEXT_FILE) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(process.env.E2E_CONTEXT_FILE, 'utf8')) as E2EContext;
}

const e2e = loadContext();
const evidenceDir = path.join(e2e.runtimeDir, 'evidence');

function record(name: string, value: unknown): void {
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(path.join(evidenceDir, name), `${JSON.stringify(value, null, 2)}\n`);
}

function playerRegion(page: Page) {
  return page.getByRole('region', { name: /^Movie player: / });
}

function subtitleSearchTab(page: Page) {
  return playerRegion(page).getByRole('region', { name: 'Subtitle search' });
}

function trackGroup(page: Page, title: string) {
  return playerRegion(page).getByRole('radiogroup', { name: `Subtitles for ${title}` });
}

async function movieIdFor(request: APIRequestContext, title: string): Promise<number> {
  const response = await request.get(
    `${e2e.baseURL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=20`,
  );
  expect(response.ok()).toBe(true);
  const browse = (await response.json()) as BrowseResponse;
  const movie = browse.items.find((item) => item.title === title);
  expect(movie, `seeded movie ${title} is browsable`).toBeDefined();
  return Number(movie!.id);
}

async function openPlayer(page: Page, request: APIRequestContext, title: string): Promise<number> {
  const movieId = await movieIdFor(request, title);
  await page.goto(`${e2e.baseURL}/movies/${String(movieId)}`);
  await page
    .locator('.details-actions')
    .getByRole('button', { name: `Play ${title} in browser` })
    .click();
  await expect(playerRegion(page)).toBeVisible({ timeout: e2e.waitBudgetMs });
  return movieId;
}

function isDownloadRequest(response: Response): boolean {
  return response.request().method() === 'POST' && response.url().includes('/subtitles/download');
}

async function readTrackLabels(page: Page): Promise<string[]> {
  return playerRegion(page)
    .locator('video')
    .evaluate((element) => {
      const video = element as HTMLVideoElement;
      return Array.from(video.querySelectorAll<HTMLTrackElement>('track[data-track-id]')).map(
        (trackElement) => trackElement.track?.label ?? trackElement.label,
      );
    });
}

async function readTrackIds(page: Page, title: string): Promise<string[]> {
  return trackGroup(page, title)
    .locator('[data-track-id]')
    .evaluateAll((elements) =>
      elements.map((element) => (element as HTMLElement).dataset.trackId ?? ''),
    );
}

async function isPaused(page: Page): Promise<boolean> {
  return playerRegion(page)
    .locator('video')
    .evaluate((element) => (element as HTMLVideoElement).paused);
}

async function startPlayback(page: Page): Promise<void> {
  const video = playerRegion(page).locator('video');
  await expect(video).toBeVisible({ timeout: e2e.waitBudgetMs });
  if (await isPaused(page)) {
    const play = playerRegion(page).getByRole('button', { name: /^play$/i });
    if (await play.isVisible()) await play.click();
  }
  await expect.poll(async () => isPaused(page), { timeout: e2e.waitBudgetMs }).toBe(false);
}

test.describe('DEV-552 grouped subtitle picker batch', () => {
  test('SMOKE-001 searches, checks two rows, downloads once and shows two new tracks', async ({
    page,
    request,
  }) => {
    test.setTimeout(e2e.waitBudgetMs);
    const fixture = e2e.subtitleProvider;
    const extra = fixture.additionalCandidates[0];
    expect(extra, 'the e2e fixture provides a second batch candidate').toBeDefined();
    const title = fixture.movieTitle;
    const movieId = await openPlayer(page, request, title);

    await startPlayback(page);
    const searchResponse = page.waitForResponse(
      (response) => response.url().includes('/subtitles/search'),
      { timeout: e2e.waitBudgetMs },
    );
    await playerRegion(page).getByRole('button', { name: 'Subtitles' }).click();
    await expect(subtitleSearchTab(page)).toBeVisible({ timeout: e2e.waitBudgetMs });
    const search = await searchResponse;
    expect(search.ok(), 'the opt-in search stream opens').toBe(true);

    await expect
      .poll(async () => (await readTrackIds(page, title)).length, { timeout: e2e.waitBudgetMs })
      .toBeGreaterThan(0);
    const tracksBefore = await readTrackIds(page, title);

    const tab = subtitleSearchTab(page);
    const firstCheckbox = tab.getByRole('checkbox', {
      name: `Select subtitle ${fixture.release}`,
    });
    const secondCheckbox = tab.getByRole('checkbox', {
      name: `Select subtitle ${extra.release}`,
    });
    await expect(tab.getByRole('listitem').filter({ hasText: fixture.release })).toHaveCount(1, {
      timeout: e2e.waitBudgetMs,
    });
    await expect(tab.getByRole('listitem').filter({ hasText: extra.release })).toHaveCount(1, {
      timeout: e2e.waitBudgetMs,
    });
    await expect(
      tab.getByRole('heading', { level: 3 }).filter({ hasText: /English/i }),
    ).toContainText('(2)');

    // The player panel keeps the native checkbox outside its visual clipping area.
    await firstCheckbox.evaluate((element: HTMLInputElement) => element.click());
    await secondCheckbox.evaluate((element: HTMLInputElement) => element.click());
    await expect(firstCheckbox).toBeChecked();
    await expect(secondCheckbox).toBeChecked();
    const batchButton = tab.getByRole('button', { name: 'Download selected (2)' });
    await expect(batchButton).toBeEnabled();
    await expect(tab.getByRole('status').filter({ hasText: '2 selected' })).toBeVisible();

    const downloads: Response[] = [];
    page.on('response', (response) => {
      if (isDownloadRequest(response)) downloads.push(response);
    });
    await batchButton.click();
    await expect.poll(() => downloads.length, { timeout: e2e.waitBudgetMs }).toBe(2);

    const downloadBodies = await Promise.all(
      downloads.map(async (response) => (await response.json()) as SubtitleDownloadResponse),
    );
    for (const response of downloads) {
      expect(response.status(), 'both batch downloads use the existing 201 route').toBe(201);
    }
    expect(
      downloadBodies.map((body) => body.track.id),
      'the batch publishes two distinct local tracks',
    ).toEqual(expect.arrayContaining([expect.any(String), expect.any(String)]));
    expect(new Set(downloadBodies.map((body) => body.track.id)).size).toBe(2);

    for (const release of [fixture.release, extra.release]) {
      const row = tab.getByRole('listitem').filter({ hasText: release });
      await expect(row.getByRole('status')).toHaveText('Done', { timeout: e2e.waitBudgetMs });
    }

    const expectedLabels = [fixture.release, extra.release];
    const publishedLabels = downloadBodies.map((body) => body.track.label);
    await expect
      .poll(
        async () => {
          const labels = await readTrackLabels(page);
          return publishedLabels.every((label) => labels.includes(label));
        },
        { timeout: e2e.waitBudgetMs },
      )
      .toBe(true);
    const newTrackIds = downloadBodies.map((body) => body.track.id);
    await expect
      .poll(
        async () => {
          const ids = await readTrackIds(page, title);
          return newTrackIds.filter((id) => ids.includes(id)).length;
        },
        { timeout: e2e.waitBudgetMs },
      )
      .toBe(2);
    const tracksAfter = await readTrackIds(page, title);
    expect(
      newTrackIds.some((id) => tracksBefore.includes(id)),
      'the batch track IDs were not in the baseline player list',
    ).toBe(false);
    const labelsAfter = await readTrackLabels(page);

    record('dev552-subtitle-batch.json', {
      movieId,
      title,
      searchStatus: search.status(),
      selectedReleases: expectedLabels,
      downloads: downloads.map((response, index) => ({
        status: response.status(),
        trackId: downloadBodies[index]?.track?.id ?? null,
        trackLabel: downloadBodies[index]?.track?.label ?? null,
      })),
      tracksBefore: tracksBefore.length,
      tracksAfter: tracksAfter.length,
      newTrackIds,
      newTrackLabels: publishedLabels.filter((label) => labelsAfter.includes(label)),
    });
  });

  test('T022 screenshot shows the home library with two providers configured', async ({
    page,
    request,
  }) => {
    test.setTimeout(e2e.waitBudgetMs);
    const status = await request.get(`${e2e.baseURL}/api/status`);
    expect(status.ok()).toBe(true);
    const statusBody = (await status.json()) as {
      checks: { name: string; state: string }[];
    };
    const providerNames = ['omdb', 'tmdb', 'subtitles'];
    const configuredProviders = statusBody.checks.filter(
      (check) => providerNames.includes(check.name) && check.state !== 'off',
    );
    const providerStates = statusBody.checks
      .filter((check) => providerNames.includes(check.name))
      .map((check) => `${check.name}:${check.state}`);
    expect(
      configuredProviders.length,
      `the screenshot stack has at least two enabled providers (${providerStates.join(', ')})`,
    ).toBeGreaterThanOrEqual(2);

    await page.goto(e2e.baseURL);
    const movies = page.getByRole('list', { name: 'Movies' });
    await expect(movies.getByRole('listitem').first()).toBeVisible({
      timeout: e2e.waitBudgetMs,
    });
    const screenshotPath = path.join(evidenceDir, 'dev552-home-library.png');
    await page.screenshot({ path: screenshotPath });
    record('dev552-home-library-screenshot.json', {
      screenshotPath,
      providerStates,
      configuredProviders: configuredProviders.map((check) => check.name),
    });
  });
});
