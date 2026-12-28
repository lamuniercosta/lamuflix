import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import type { components } from '../src/api/types';
import { startPlayback } from './startPlayback';

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  subtitleFixtures: { listed: { title: string } };
}

type BrowseResponse = components['schemas']['BrowseMoviesResponse'];
type SubtitleCandidateDto = components['schemas']['SubtitleSearchCandidateDto'];
type SubtitleProviderOutcomeDto = components['schemas']['SubtitleProviderOutcomeDto'];
type SubtitleTrackDto = components['schemas']['SubtitleTrackDto'];

const context = loadContext();
const evidenceDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '.runtime/evidence');
const evidenceFile = path.join(evidenceDir, 'dev593-find-subtitles-dialog.json');
const records: Record<string, unknown>[] = [];

/** FR-014: one dialog-scoped search fans out across the preferred language. */
const LANGUAGE = 'en';
const QUOTA = { remainingDownloads: 90, resetAtUtc: null };

/**
 * Two providers, each answering with its own row (SC-008). The e2e stack configures a single
 * subtitle provider, so both settled events are served deterministically at the browser network
 * boundary in the generated `text/event-stream` shape the API produces; `dev525` and `dev552`
 * keep proving the real provider search and batch routes against the stack.
 */
const PROVIDER_A: SubtitleProviderOutcomeDto = {
  providerId: 'OpenSubtitles',
  state: 'ok',
  reason: 'ok',
  quota: QUOTA,
};
const PROVIDER_B: SubtitleProviderOutcomeDto = {
  providerId: 'SubDl',
  state: 'ok',
  reason: 'ok',
  quota: QUOTA,
};
const CANDIDATE_A: SubtitleCandidateDto = {
  candidateId: 'dev593-provider-a',
  language: LANGUAGE,
  releaseName: 'Big Buck Bunny 2008 1080p DEV593-PROVIDER-A',
  matchPercent: 98,
  downloadCount: 1204,
  providerId: PROVIDER_A.providerId,
  hashMatch: false,
};
const CANDIDATE_B: SubtitleCandidateDto = {
  candidateId: 'dev593-provider-b',
  language: LANGUAGE,
  releaseName: 'Big Buck Bunny 2008 720p DEV593-PROVIDER-B',
  matchPercent: 91,
  downloadCount: 860,
  providerId: PROVIDER_B.providerId,
  hashMatch: false,
};
const TRACK_A: SubtitleTrackDto = {
  id: 'dev593-track-a',
  label: 'Big Buck Bunny (2008)-en A',
  language: LANGUAGE,
  isDefault: false,
  provider: CANDIDATE_A.providerId,
  releaseName: CANDIDATE_A.releaseName,
};
const TRACK_B: SubtitleTrackDto = {
  id: 'dev593-track-b',
  label: 'Big Buck Bunny (2008)-en B',
  language: LANGUAGE,
  isDefault: false,
  provider: CANDIDATE_B.providerId,
  releaseName: CANDIDATE_B.releaseName,
};
const CUE_TEXT = 'First row caption from the two-provider dialog.';
const VTT = `WEBVTT\n\n00:00:00.000 --> 00:01:00.000\n${CUE_TEXT}\n`;

function loadContext(): E2EContext {
  const file = process.env.E2E_CONTEXT_FILE;
  if (!file) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(file, 'utf8')) as E2EContext;
}

function record(entry: Record<string, unknown>): void {
  records.push(entry);
}

test.afterAll(() => {
  mkdirSync(evidenceDir, { recursive: true });
  writeFileSync(
    evidenceFile,
    `${JSON.stringify({ baseURL: context.baseURL, records }, null, 2)}\n`,
  );
});

function sseFrame(event: string, data: unknown): string {
  return `event: ${event}\ndata: ${JSON.stringify(data)}\n\n`;
}

function playerRegion(page: Page) {
  return page.getByRole('region', { name: /^Movie player: / });
}

function playerVideo(page: Page) {
  return playerRegion(page).locator('video');
}

function findSubtitlesDialog(page: Page) {
  return playerRegion(page).getByRole('dialog', { name: /^Find subtitles/ });
}

function trackGroup(page: Page, title: string) {
  return playerRegion(page).getByRole('radiogroup', { name: `Subtitles for ${title}` });
}

async function movieIdFor(request: APIRequestContext, title: string): Promise<number> {
  const response = await request.get(
    `${context.baseURL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=20`,
  );
  expect(response.ok()).toBe(true);
  const browse = (await response.json()) as BrowseResponse;
  const movie = browse.items.find((item) => item.title === title);
  expect(movie, `seeded movie ${title} is browsable`).toBeDefined();
  return Number(movie!.id);
}

async function isPaused(page: Page): Promise<boolean> {
  return playerVideo(page).evaluate((element) => (element as HTMLVideoElement).paused);
}

test.describe('DEV-593 in-player Find subtitles dialog', () => {
  test('SMOKE-003 two-provider batch closes the popup, publishes both tracks and activates the first', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs);
    const title = context.subtitleFixtures.listed.title;
    const movieId = await movieIdFor(request, title);
    const searchRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles/search(?:\\?|$)`);
    const downloadRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles/download$`);
    const trackListRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles$`);
    const contentRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles/[^/]+/content$`);
    const timingRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles/[^/]+/timing$`);

    const downloadIds: string[] = [];
    const settledProviders: string[] = [];

    await page.route(searchRoute, async (route) => {
      settledProviders.push(PROVIDER_A.providerId, PROVIDER_B.providerId);
      await route.fulfill({
        status: 200,
        contentType: 'text/event-stream',
        headers: { 'Cache-Control': 'no-cache' },
        body: [
          sseFrame('providerSettled', {
            provider: PROVIDER_A,
            candidates: [CANDIDATE_A],
            downloadAvailability: { enabled: true, reason: '' },
          }),
          sseFrame('providerSettled', {
            provider: PROVIDER_B,
            candidates: [CANDIDATE_B],
            downloadAvailability: { enabled: true, reason: '' },
          }),
          sseFrame('searchCompleted', { settledProviderCount: 2 }),
        ].join(''),
      });
    });

    await page.route(downloadRoute, async (route) => {
      const body = (await route.request().postDataJSON()) as { candidateId: string };
      downloadIds.push(body.candidateId);
      const track = body.candidateId === CANDIDATE_A.candidateId ? TRACK_A : TRACK_B;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          track,
          quota: { remainingDownloads: 40 - downloadIds.length, resetAtUtc: null },
        }),
      });
    });

    await page.route(trackListRoute, async (route) => {
      const published = downloadIds.length >= 2 ? [TRACK_A, TRACK_B] : [];
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(published),
      });
    });

    await page.route(contentRoute, async (route) => {
      await route.fulfill({ status: 200, contentType: 'text/vtt', body: VTT });
    });

    await page.route(timingRoute, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ status: 'unclear', delayMs: 0 }),
      });
    });

    await page.goto(`${context.baseURL}/movies/${String(movieId)}`);
    await page
      .locator('.details-actions')
      .getByRole('button', { name: `Play ${title} in browser` })
      .click();
    await expect(playerRegion(page)).toBeVisible({ timeout: context.waitBudgetMs });
    await startPlayback(playerRegion(page), context.waitBudgetMs);

    await playerRegion(page).getByRole('button', { name: 'Subtitles' }).click();
    await expect(
      playerRegion(page).getByRole('region', { name: `Subtitle settings for ${title}` }),
    ).toBeVisible({ timeout: context.waitBudgetMs });
    await playerRegion(page).getByRole('button', { name: 'Find more subtitles' }).click();

    const dialog = findSubtitlesDialog(page);
    await expect(dialog).toBeVisible({ timeout: context.waitBudgetMs });
    await expect(dialog.getByRole('heading', { name: /^Find subtitles · / })).toBeVisible();

    const firstRow = dialog.getByRole('checkbox', {
      name: `Select subtitle ${CANDIDATE_A.releaseName}`,
    });
    const secondRow = dialog.getByRole('checkbox', {
      name: `Select subtitle ${CANDIDATE_B.releaseName}`,
    });
    await expect(firstRow).toBeVisible({ timeout: context.waitBudgetMs });
    await expect(secondRow).toBeVisible({ timeout: context.waitBudgetMs });
    await expect(dialog.getByText(CANDIDATE_A.providerId).first()).toBeVisible();
    await expect(dialog.getByText(CANDIDATE_B.providerId).first()).toBeVisible();

    await firstRow.evaluate((element: HTMLInputElement) => element.click());
    await secondRow.evaluate((element: HTMLInputElement) => element.click());
    await expect(firstRow).toBeChecked();
    await expect(secondRow).toBeChecked();

    const downloadButton = dialog.getByRole('button', { name: 'Download 2' });
    await expect(downloadButton).toBeEnabled();
    await downloadButton.click();

    // FR-024: every row succeeded, so the popup closes on its own.
    await expect(dialog).toBeHidden({ timeout: context.waitBudgetMs });
    await expect.poll(() => downloadIds.length, { timeout: context.waitBudgetMs }).toBe(2);
    expect(downloadIds, 'the batch follows popup display order').toEqual([
      CANDIDATE_A.candidateId,
      CANDIDATE_B.candidateId,
    ]);

    const group = trackGroup(page, title);
    for (const track of [TRACK_A, TRACK_B]) {
      await expect(group.locator(`[data-track-id="${track.id}"]`)).toBeVisible({
        timeout: context.waitBudgetMs,
      });
    }
    // FR-024: the first successful row in popup display order is the active track.
    await expect(group.locator(`[data-track-id="${TRACK_A.id}"]`)).toHaveAttribute(
      'aria-checked',
      'true',
      { timeout: context.waitBudgetMs },
    );
    await expect(group.locator(`[data-track-id="${TRACK_B.id}"]`)).toHaveAttribute(
      'aria-checked',
      'false',
    );

    // the active track renders its cues while the video keeps playing
    await expect
      .poll(
        async () =>
          playerVideo(page).evaluate((element) => {
            const video = element as HTMLVideoElement;
            return Array.from(video.querySelectorAll<HTMLTrackElement>('track[data-track-id]')).map(
              (trackElement) => ({
                trackId: trackElement.dataset.trackId ?? '',
                mode: trackElement.track?.mode ?? 'disabled',
                cues: Array.from(trackElement.track?.activeCues ?? []).map(
                  (cue) => (cue as VTTCue).text,
                ),
              }),
            );
          }),
        { timeout: context.waitBudgetMs },
      )
      .toEqual(
        expect.arrayContaining([
          expect.objectContaining({ trackId: TRACK_A.id, cues: [CUE_TEXT] }),
        ]),
      );
    expect(await isPaused(page), 'the video never paused for the batch').toBe(false);

    record({
      smoke: 'SMOKE-003',
      movieId,
      title,
      settledProviders,
      downloadIds,
      tracks: [TRACK_A, TRACK_B],
      activeTrackId: TRACK_A.id,
      cueText: CUE_TEXT,
    });
  });

  test('FR-011 native fullscreen exit with the popup open dismisses it through the common path', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs);
    const title = context.subtitleFixtures.listed.title;
    const movieId = await movieIdFor(request, title);
    const searchRoute = new RegExp(`/api/movies/${String(movieId)}/subtitles/search(?:\\?|$)`);
    await page.route(searchRoute, async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'text/event-stream',
        headers: { 'Cache-Control': 'no-cache' },
        body: [
          sseFrame('providerSettled', {
            provider: PROVIDER_A,
            candidates: [CANDIDATE_A],
            downloadAvailability: { enabled: true, reason: '' },
          }),
          sseFrame('searchCompleted', { settledProviderCount: 1 }),
        ].join(''),
      });
    });

    await page.goto(`${context.baseURL}/movies/${String(movieId)}`);
    await page
      .locator('.details-actions')
      .getByRole('button', { name: `Play ${title} in browser` })
      .click();
    await expect(playerRegion(page)).toBeVisible({ timeout: context.waitBudgetMs });
    await startPlayback(playerRegion(page), context.waitBudgetMs);

    // a real click is the user gesture native fullscreen needs
    await playerRegion(page)
      .getByRole('button', { name: /enter fullscreen/i })
      .click();
    await expect
      .poll(() => page.evaluate(() => document.fullscreenElement !== null), {
        timeout: context.waitBudgetMs,
      })
      .toBe(true);

    await playerRegion(page).getByRole('button', { name: 'Subtitles' }).click();
    const panel = playerRegion(page).getByRole('region', {
      name: `Subtitle settings for ${title}`,
    });
    await expect(panel).toBeVisible({ timeout: context.waitBudgetMs });
    const findMore = playerRegion(page).getByRole('button', { name: 'Find more subtitles' });
    await findMore.click();
    const dialog = findSubtitlesDialog(page);
    await expect(dialog).toBeVisible({ timeout: context.waitBudgetMs });

    // leave native fullscreen the way the browser does on a real Escape: no page keydown
    await page.evaluate(() => document.exitFullscreen());
    await expect
      .poll(() => page.evaluate(() => document.fullscreenElement !== null), {
        timeout: context.waitBudgetMs,
      })
      .toBe(false);

    await expect(dialog).toBeHidden({ timeout: context.waitBudgetMs });
    await expect(panel).toBeVisible();
    await expect(findMore).toBeFocused();
    expect(await isPaused(page), 'leaving fullscreen never paused playback').toBe(false);
  });
});
