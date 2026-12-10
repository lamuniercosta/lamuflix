import { execFile } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { promisify } from 'node:util';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import type { components } from '../src/api/types';

const execFileAsync = promisify(execFile);

type BrowseResponse = components['schemas']['BrowseMoviesResponse'];

interface SubtitleProviderFixture {
  movieTitle: string;
  language: string;
  fileId: number;
  release: string;
  downloadCount: number;
  additionalCandidates: { fileId: number; release: string; downloadCount: number }[];
}

interface SubtitleProviderRequest {
  method: string;
  path: string;
  query: Record<string, string>;
  outcome: string;
}

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  project: string;
  composeFiles: string[];
  envFile: string;
  stubService: string;
  subtitleProvider: SubtitleProviderFixture;
}

function loadContext(): E2EContext {
  if (!process.env.E2E_CONTEXT_FILE) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(process.env.E2E_CONTEXT_FILE, 'utf8')) as E2EContext;
}

const e2e = loadContext();

async function stubSubtitleRequests(): Promise<SubtitleProviderRequest[]> {
  const [baseCompose, overlayCompose] = e2e.composeFiles;
  const result = await execFileAsync(
    process.env.DOCKER ?? 'docker',
    [
      'compose',
      '-p',
      e2e.project,
      '-f',
      baseCompose,
      '-f',
      overlayCompose,
      '--env-file',
      e2e.envFile,
      'exec',
      '-T',
      e2e.stubService,
      'node',
      '/e2e/stub.mjs',
      'control',
      'status',
    ],
    { timeout: e2e.waitBudgetMs, maxBuffer: 20 * 1024 * 1024, windowsHide: true },
  );
  const status = JSON.parse(result.stdout.trim()) as {
    subtitleProviderRequests?: SubtitleProviderRequest[];
  };
  return status.subtitleProviderRequests ?? [];
}

function playerRegion(page: Page) {
  return page.getByRole('region', { name: /^Movie player: / });
}

function findSubtitlesDialog(page: Page) {
  return playerRegion(page).getByRole('dialog', { name: /^Find subtitles/ });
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

async function openPlayer(page: Page, request: APIRequestContext, title: string): Promise<void> {
  const movieId = await movieIdFor(request, title);
  await page.goto(`${e2e.baseURL}/movies/${String(movieId)}`);
  await page
    .locator('.details-actions')
    .getByRole('button', { name: `Play ${title} in browser` })
    .click();
  await expect(playerRegion(page)).toBeVisible({ timeout: e2e.waitBudgetMs });
}

async function startPlayback(page: Page): Promise<void> {
  const video = playerRegion(page).locator('video');
  await expect(video).toBeVisible({ timeout: e2e.waitBudgetMs });
  const paused = await video.evaluate((element) => (element as HTMLVideoElement).paused);
  if (paused) {
    const play = playerRegion(page).getByRole('button', { name: /^play$/i });
    if (await play.isVisible()) await play.click();
  }
  await expect
    .poll(async () => video.evaluate((element) => (element as HTMLVideoElement).paused), {
      timeout: e2e.waitBudgetMs,
    })
    .toBe(false);
}

test.describe('DEV-595 hash-exact subtitle stage', () => {
  test('SMOKE-001 lists marked hash rows above broad rows with one overlapping result', async ({
    page,
    request,
  }) => {
    test.setTimeout(e2e.waitBudgetMs);
    const fixture = e2e.subtitleProvider;
    const overlapping = fixture.release;
    const markedByHash = fixture.additionalCandidates[1]?.release;
    const broadOnly = fixture.additionalCandidates[0]?.release;
    expect(markedByHash, 'the fixture marks a second hash row').toBeDefined();
    expect(broadOnly, 'the fixture keeps one broad-only row').toBeDefined();

    await openPlayer(page, request, fixture.movieTitle);
    await startPlayback(page);
    await playerRegion(page).getByRole('button', { name: 'Subtitles' }).click();
    await expect(
      playerRegion(page).getByRole('region', {
        name: `Subtitle settings for ${fixture.movieTitle}`,
      }),
    ).toBeVisible({ timeout: e2e.waitBudgetMs });

    const searchResponse = page.waitForResponse(
      (response) => response.url().includes('/subtitles/search'),
      { timeout: e2e.waitBudgetMs },
    );
    await playerRegion(page).getByRole('button', { name: 'Find more subtitles' }).click();
    const dialog = findSubtitlesDialog(page);
    await expect(dialog).toBeVisible({ timeout: e2e.waitBudgetMs });
    expect((await searchResponse).status(), 'the search stream opens').toBe(200);

    const group = dialog.locator('[data-language]').first();
    await expect(group).toHaveAttribute('data-group-status', 'ready', {
      timeout: e2e.waitBudgetMs,
    });

    const renderedOrder = await group
      .getByRole('checkbox')
      .evaluateAll((elements) =>
        elements.map((element) => element.getAttribute('aria-label') ?? ''),
      );
    expect(renderedOrder.length, 'the merged search keeps one row per provider file id').toBe(3);
    expect(
      [...renderedOrder.slice(0, 2)].sort(),
      'both marked hash rows are listed above the broad row',
    ).toEqual([`Select subtitle ${markedByHash}`, `Select subtitle ${overlapping}`].sort());
    expect(renderedOrder[2]).toBe(`Select subtitle ${broadOnly}`);
    expect(
      await group.getByRole('checkbox', { name: `Select subtitle ${overlapping}` }).count(),
      'the overlapping provider file id appears once',
    ).toBe(1);
    expect(
      await group.locator('.find-exact-file').count(),
      'only the two marked rows carry the existing exact mark',
    ).toBe(2);
    expect(await group.locator('tbody tr').first().textContent()).toContain('Exact file');

    const headers = await group
      .getByRole('columnheader')
      .evaluateAll((elements) => elements.map((element) => element.textContent ?? ''));
    expect(headers, 'no new badge, column or control is added').toEqual([
      'Tick',
      'Release',
      'Match',
      'Downloads',
      'Provider',
    ]);

    const hashRequests = (await stubSubtitleRequests()).filter(
      (entry) => entry.outcome === 'search-hash-candidates',
    );
    expect(
      hashRequests.length,
      'the assembled app issued the dedicated moviehash request',
    ).toBeGreaterThan(0);
    expect(hashRequests[0]?.query['moviehash']).toMatch(/^[0-9a-f]{16}$/);
    expect(hashRequests[0]?.query['query'], 'the hash request sends no file stem').toBeUndefined();
    expect(
      hashRequests.every((entry) => !('filename' in entry.query) && !('file_name' in entry.query)),
      'no file-name request is issued',
    ).toBe(true);
  });
});
