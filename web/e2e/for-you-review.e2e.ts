import { readFileSync } from 'node:fs';
import { expect, test, type APIRequestContext, type Locator, type Page } from '@playwright/test';
import type { components } from '../src/api/types';

interface CatalogMovie {
  title: string;
  relativePath: string;
}

interface E2EContext {
  baseURL: string;
  seedTitles: string[];
  waitBudgetMs: number;
  forYouCatalog?: CatalogMovie[];
}

type BrowseResponse = components['schemas']['BrowseMoviesResponse'];
type RowsResponse = components['schemas']['RecommendationRowsDto'];
type Row = components['schemas']['RecommendationRowDto'];
type RowKind = Row['kind'];
type RowItem = components['schemas']['RecommendationRowItemDto'];

function loadContext(): E2EContext {
  const file = process.env.E2E_CONTEXT_FILE;
  if (!file) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(file, 'utf8')) as E2EContext;
}

const context = loadContext();

const SEED_TITLE = context.seedTitles[0];

const ROWS_PATH = '/api/recommendations/rows';
const ROWS_ENDPOINT = '/api/recommendations/rows';
const INITIAL_ROW_COUNT = 8;
const REVEAL_STEP = 6;
const END_MARKER_TEXT = "You've reached the end of your rows.";
const EXPLORE_HREF = '/explore';
const REQUIRED_ROWS = 2;
const REQUIRED_STABLE_READS = 3;
const STABILITY_INTERVAL_MS = 750;
const RELOAD_MARKER = '__dev603NoReload';
const REVEAL_ATTEMPTS = 40;
const REVEAL_SETTLE_MS = 300;

const GENRE_PLURALS: Readonly<Record<string, string>> = {
  Comedy: 'Comedies',
  Romance: 'Romances',
  Fantasy: 'Fantasies',
  History: 'Histories',
  Documentary: 'Documentaries',
  Family: 'Families',
  Mystery: 'Mysteries',
};

/** Independent oracle for the row heading sentence per kind (spec SMOKE-001). */
function expectedRowTitle(row: Pick<Row, 'kind' | 'subject'>): string {
  const subjectName = row.subject?.name ?? '';
  const genre = GENRE_PLURALS[subjectName] ?? `${subjectName}s`;
  const titles: Record<RowKind, string> = {
    series: 'Next in a series',
    becauseYouLiked: `Because you liked ${subjectName}`,
    recent: 'Recently added',
    short: 'Under 100 minutes',
    genreToWatch: `${genre} to watch`,
    highlyRated: 'Highly rated, not seen yet',
    romcomsLoved: 'Rom-coms you loved',
    genreLoved: `${genre} you loved`,
    director: `More from ${subjectName}`,
    actor: `${subjectName} films`,
    highestRated: 'Your highest rated',
    decadeLoved: `${row.subject?.id ?? ''}s favourites`,
  };
  return titles[row.kind];
}

async function readBrowse(request: APIRequestContext): Promise<BrowseResponse> {
  const response = await request.get(
    `${context.baseURL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=100`,
  );
  expect(response.ok()).toBe(true);
  return (await response.json()) as BrowseResponse;
}

async function readRows(request: APIRequestContext): Promise<RowsResponse> {
  const response = await request.get(`${context.baseURL}${ROWS_ENDPOINT}`);
  expect(response.ok(), 'GET /api/recommendations/rows succeeds').toBe(true);
  return (await response.json()) as RowsResponse;
}

function rowsSignature(rows: RowsResponse): string {
  return rows.rows
    .map((row) => `${row.key}/${row.items.map((item) => String(item.movie.id)).join('.')}`)
    .join('|');
}

async function ensureSeedLiked(page: Page, request: APIRequestContext): Promise<void> {
  await page.goto(context.baseURL);
  const grid = page.getByRole('list', { name: 'Movies' });
  const likedButton = grid.getByRole('button', {
    name: `Clear liked review, ${SEED_TITLE}`,
    exact: true,
  });
  const likeButton = grid.getByRole('button', { name: `Like, ${SEED_TITLE}`, exact: true });
  await expect(likeButton.or(likedButton)).toBeVisible({ timeout: context.waitBudgetMs });
  if (await likedButton.isVisible()) {
    return;
  }

  await likeButton.click();
  await expect(likedButton).toBeVisible({ timeout: context.waitBudgetMs });
  await expect
    .poll(
      async () =>
        (await readBrowse(request)).items.find((movie) => movie.title === SEED_TITLE)?.review,
      { timeout: context.waitBudgetMs },
    )
    .toBe('liked');
}

/**
 * Polls the rows endpoint until the staged catalog is fully enriched and the composed feed
 * stops changing, so row assertions never race the enrichment pipeline.
 */
async function waitForSettledRows(request: APIRequestContext): Promise<RowsResponse> {
  const deadline = Date.now() + context.waitBudgetMs * 8;
  const catalogTitles = new Set(catalogMovies().map((movie) => movie.title));
  let latest: RowsResponse = { hasSeeds: false, rows: [] };
  let previousSignature: string | null = null;
  let stableReads = 0;
  let enriched = 0;

  while (Date.now() < deadline) {
    const browse = await readBrowse(request);
    enriched = browse.items.filter(
      (movie) => catalogTitles.has(movie.title) && movie.enrichmentStatus === 'Enriched',
    ).length;
    latest = await readRows(request);
    const signature = rowsSignature(latest);
    stableReads = signature === previousSignature ? stableReads + 1 : 1;
    previousSignature = signature;

    if (
      enriched === catalogTitles.size &&
      latest.rows.length >= REQUIRED_ROWS &&
      stableReads >= REQUIRED_STABLE_READS
    ) {
      return latest;
    }

    await sleep(STABILITY_INTERVAL_MS);
  }

  throw new Error(
    `For You rows preflight: observed ${latest.rows.length} rows (required at least ${REQUIRED_ROWS}), ${enriched}/${catalogTitles.size} enriched catalog movies and ${stableReads} stable reads before the feed settled`,
  );
}

function catalogMovies(): CatalogMovie[] {
  const catalog = context.forYouCatalog;
  if (catalog === undefined || catalog.length === 0) {
    throw new Error(
      'e2e context is missing forYouCatalog; run the suite through npm run e2e so the runner stages the DEV-517 catalog',
    );
  }
  return catalog;
}

async function importForYouCatalog(request: APIRequestContext): Promise<void> {
  for (const movie of catalogMovies()) {
    const imported = await request.post(`${context.baseURL}/api/movies/import`, {
      data: { folderPath: movie.relativePath },
    });
    expect(
      [202, 409],
      `import ${movie.title} expected 202 or 409, got ${imported.status()}`,
    ).toContain(imported.status());
  }
}

async function removeForYouCatalog(request: APIRequestContext): Promise<void> {
  const catalogTitles = new Set(catalogMovies().map((movie) => movie.title));
  const browse = await readBrowse(request);
  for (const movie of browse.items) {
    if (!catalogTitles.has(movie.title)) {
      continue;
    }
    const deleted = await request.delete(`${context.baseURL}/api/movies/${String(movie.id)}`);
    expect([204, 404], `delete ${movie.title} expected 204 or 404`).toContain(deleted.status());
  }
}

async function ignoreStatuses(promise: Promise<{ status(): number }>): Promise<void> {
  await (await promise).status();
}

async function resetFeedbackState(request: APIRequestContext): Promise<void> {
  const browse = await readBrowse(request);
  await Promise.all(
    browse.items.flatMap((movie) => {
      const movieUrl = `${context.baseURL}/api/movies/${String(movie.id)}`;
      return [
        ignoreStatuses(request.put(`${movieUrl}/review`, { data: { review: 'none' } })),
        ignoreStatuses(request.delete(`${movieUrl}/watched`)),
        ignoreStatuses(request.delete(`${movieUrl}/not-interested`)),
        ignoreStatuses(request.delete(`${movieUrl}/watchlist`)),
      ];
    }),
  );
}

function sleep(milliseconds: number): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, milliseconds);
  });
}

function forYouPage(page: Page): Locator {
  return page.locator('section.for-you-page');
}

function rowSections(page: Page): Locator {
  return forYouPage(page).locator('section.for-you-row');
}

function cardTitles(scope: Page | Locator): Locator {
  return scope.locator('article.movie-card .movie-card-title a');
}

function card(scope: Page | Locator, title: string): Locator {
  const root: Page = 'page' in scope ? scope.page() : scope;
  return scope
    .locator('article.movie-card')
    .filter({ has: root.getByRole('link', { name: title, exact: true }) });
}

function cardIds(scope: Page | Locator): Promise<number[]> {
  return cardTitles(scope).evaluateAll((links) =>
    links.map((link) => Number((link.getAttribute('href') ?? '').split('/').at(-1))),
  );
}

async function markNoReload(page: Page): Promise<void> {
  await page.evaluate((key) => {
    (window as unknown as Record<string, unknown>)[key] = 'kept';
  }, RELOAD_MARKER);
}

async function expectNoReload(page: Page, action: string): Promise<void> {
  const marker = await page.evaluate(
    (key) => (window as unknown as Record<string, unknown>)[key] ?? null,
    RELOAD_MARKER,
  );
  expect(marker, `${action} must not reload the page`).toBe('kept');
}

async function openForYou(page: Page): Promise<void> {
  await page.goto(`${context.baseURL}/for-you`);
  await expect(page.getByRole('heading', { name: 'For You', exact: true })).toBeVisible({
    timeout: context.waitBudgetMs,
  });
  await expect
    .poll(() => rowSections(page).count(), { timeout: context.waitBudgetMs })
    .toBeGreaterThan(0);
}

/**
 * Scrolls to the bottom until the end marker replaces the sentinel, returning the row count
 * observed after every scroll so the six-row reveal step can be checked.
 */
async function revealEveryRow(page: Page): Promise<number[]> {
  const counts: number[] = [];
  for (let attempt = 0; attempt < REVEAL_ATTEMPTS; attempt += 1) {
    counts.push(await rowSections(page).count());
    if (await page.locator('.for-you-end-marker').isVisible()) {
      return counts;
    }
    await page.evaluate(() => {
      window.scrollTo(0, document.body.scrollHeight);
    });
    await page.waitForTimeout(REVEAL_SETTLE_MS);
  }
  throw new Error(
    `For You reveal: the end marker never appeared after ${String(REVEAL_ATTEMPTS)} scroll steps (last row count ${String(counts.at(-1) ?? 0)})`,
  );
}

test.describe('DEV-603 For You rows feed', () => {
  test('DEV-603 SMOKE-001 shows eight rows first, six more per scroll and the Explore end marker', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 4);
    try {
      await resetFeedbackState(request);
      await importForYouCatalog(request);
      await ensureSeedLiked(page, request);
      const expected = await waitForSettledRows(request);

      await openForYou(page);

      const total = expected.rows.length;
      const initial = Math.min(INITIAL_ROW_COUNT, total);
      console.log(`DEV-603 SMOKE-001: composed rows = ${String(total)}`);
      expect(await rowSections(page).count(), 'the first reveal stops at eight rows').toBe(initial);
      await expect(page.locator('.for-you-end-marker')).toHaveCount(total > initial ? 0 : 1);

      const counts = await revealEveryRow(page);
      if (total > INITIAL_ROW_COUNT) {
        expect(counts.length, 'the feed needed more than one scroll step').toBeGreaterThan(1);
        for (const [index, count] of counts.entries()) {
          expect(
            count,
            `scroll step ${String(index)} reveals at most ${String(REVEAL_STEP)} more rows`,
          ).toBeLessThanOrEqual(INITIAL_ROW_COUNT + REVEAL_STEP * (index + 1));
        }
        expect(counts.at(-1), 'the tail of the feed matches the endpoint').toBeGreaterThan(initial);
      }
      expect(counts.at(-1), 'every composed row is revealed').toBe(total);

      const renderedKeys = await rowSections(page).evaluateAll((sections) =>
        sections.map((section) => section.dataset.rowKey ?? ''),
      );
      expect(renderedKeys, 'rows render in the composed order').toEqual(
        expected.rows.map((row) => row.key),
      );

      const headings = await rowSections(page).locator('h2').allTextContents();
      expect(headings, 'the rendered headings match the formatted sentence per row kind').toEqual(
        expected.rows.map((row) => expectedRowTitle(row)),
      );

      const endMarker = page.locator('.for-you-end-marker');
      await expect(endMarker).toBeVisible({ timeout: context.waitBudgetMs });
      await expect(endMarker).toContainText(END_MARKER_TEXT);
      const explore = endMarker.getByRole('link', { name: 'Explore', exact: true });
      await expect(explore).toHaveAttribute('href', EXPLORE_HREF);

      await explore.click();
      await expect(page).toHaveURL(new RegExp(`${EXPLORE_HREF}$`));
    } finally {
      await resetFeedbackState(request);
      await removeForYouCatalog(request);
    }
  });

  test('DEV-603 SMOKE-002 shows one evidence line under the title and the Watched badge', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 4);
    try {
      await resetFeedbackState(request);
      await importForYouCatalog(request);
      await ensureSeedLiked(page, request);
      const settled = await waitForSettledRows(request);

      const evidenceRow = settled.rows.find((row) => row.kind === 'becauseYouLiked');
      expect(evidenceRow, 'the settled feed composes a becauseYouLiked row').toBeDefined();
      const withEvidence = (evidenceRow as Row).items.filter(
        (item) => typeof item.evidence === 'string' && item.evidence !== '',
      );
      expect(
        withEvidence.length,
        'the becauseYouLiked row carries at least one item with evidence',
      ).toBeGreaterThan(0);
      const otherRow = settled.rows.find((row) => row.kind !== 'becauseYouLiked');
      expect(otherRow, 'the settled feed composes a second row of another kind').toBeDefined();
      const otherItem = (otherRow as Row).items[0];

      await openForYou(page);
      await revealEveryRow(page);

      const evidenceRowElement = rowSections(page).filter({
        has: page.getByRole('heading', {
          name: expectedRowTitle(evidenceRow as Row),
          exact: true,
        }),
      });
      await expect(evidenceRowElement).toHaveCount(1);

      for (const item of (evidenceRow as Row).items) {
        const cardElement = card(evidenceRowElement, item.movie.title);
        const lines = cardElement.locator('.movie-card-evidence-line');
        const evidence: string | null = item.evidence;
        if (evidence === null || evidence === '') {
          await expect(lines, `${item.movie.title} carries no evidence line`).toHaveCount(0);
          continue;
        }
        await expect(lines, `${item.movie.title} carries exactly one evidence line`).toHaveCount(1);
        await expect(lines).toHaveText(evidence);
        await expect(lines).toHaveAttribute('title', evidence);
        await expect(
          cardElement.locator('.movie-card-title + .movie-card-evidence-line'),
          'the evidence line sits directly under the title',
        ).toHaveCount(1);
      }

      const otherRowElement = rowSections(page).filter({
        has: page.getByRole('heading', {
          name: expectedRowTitle(otherRow as Row),
          exact: true,
        }),
      });
      await expect(otherRowElement).toHaveCount(1);
      await expect(
        card(otherRowElement, otherItem.movie.title).locator('.movie-card-evidence-line'),
        'a card of another row shows no evidence line',
      ).toHaveCount(0);

      // The composed feed drops a film once it is watched, so a Watched badge only survives on a
      // rewatch row: watch the whole becauseYouLiked row and let the composer re-route it.
      const rewatchIds = (evidenceRow as Row).items.map((item) => Number(item.movie.id));
      for (const movieId of rewatchIds) {
        const marked = await request.post(
          `${context.baseURL}/api/movies/${String(movieId)}/watched`,
        );
        expect([200, 201, 204, 409], `watch movie ${String(movieId)} expected success`).toContain(
          marked.status(),
        );
      }

      const rewatchRows = await waitForSettledRows(request);
      const watchedEntry = rewatchRows.rows
        .flatMap((row) => row.items.map((item) => ({ row, item })))
        .find((entry) => entry.item.movie.isWatched);
      expect(
        watchedEntry,
        'the watched films re-compose into the feed with isWatched set',
      ).toBeDefined();
      const watchedEntryRow = (watchedEntry as { row: Row; item: RowItem }).row;
      const watchedTitle = (watchedEntry as { row: Row; item: RowItem }).item.movie.title;

      await page.reload();
      await expect(page.getByRole('heading', { name: 'For You', exact: true })).toBeVisible({
        timeout: context.waitBudgetMs,
      });
      await revealEveryRow(page);

      const watchedRowElement = rowSections(page).filter({
        has: page.getByRole('heading', {
          name: expectedRowTitle(watchedEntryRow),
          exact: true,
        }),
      });
      await expect(watchedRowElement).toHaveCount(1);
      await expect(
        card(watchedRowElement, watchedTitle).getByRole('img', { name: 'Watched', exact: true }),
        'the watched card exposes the Watched badge by accessible name',
      ).toBeVisible();
    } finally {
      await resetFeedbackState(request);
      await removeForYouCatalog(request);
    }
  });

  test('DEV-603 SMOKE-003 changes only the actioned card, without a reload or a rows refetch', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 4);
    try {
      await resetFeedbackState(request);
      await importForYouCatalog(request);
      await ensureSeedLiked(page, request);
      const settled = await waitForSettledRows(request);
      const likedRow =
        settled.rows.find((row) => row.kind === 'becauseYouLiked') ?? settled.rows[0];
      const target = likedRow.items.find((item) => !item.movie.isWatched) ?? likedRow.items[0];
      const targetTitle = target.movie.title;

      const rowsRequests: string[] = [];
      page.on('request', (received) => {
        if (received.url().includes(ROWS_PATH)) {
          rowsRequests.push(received.url());
        }
      });

      await openForYou(page);
      await revealEveryRow(page);
      await expect(
        page.locator('.for-you-end-marker'),
        'the page is scrolled past its first reveal to the end of the feed',
      ).toBeVisible({ timeout: context.waitBudgetMs });
      await expect.poll(() => rowsRequests.length, { timeout: context.waitBudgetMs }).toBe(1);
      await markNoReload(page);

      const rowElement = rowSections(page).filter({
        has: page.getByRole('heading', { name: expectedRowTitle(likedRow), exact: true }),
      });
      const orderBefore = await cardIds(rowElement);
      const targetCard = card(rowElement, targetTitle);
      await expect(targetCard).toBeVisible({ timeout: context.waitBudgetMs });

      const like = targetCard.getByRole('button', { name: `Like, ${targetTitle}`, exact: true });
      await expect(like).toBeEnabled({ timeout: context.waitBudgetMs });
      await like.click();
      await expect(
        targetCard.getByRole('button', {
          name: `Clear liked review, ${targetTitle}`,
          exact: true,
        }),
      ).toBeVisible({ timeout: context.waitBudgetMs });

      await expectNoReload(page, 'Like');
      expect(await cardIds(rowElement), 'the row keeps its order and card count').toEqual(
        orderBefore,
      );
      await expect.poll(() => rowsRequests.length, { timeout: context.waitBudgetMs }).toBe(1);
      await expect(rowSections(page)).toHaveCount(settled.rows.length);

      const otherTitles = (likedRow.items as RowItem[])
        .map((item) => item.movie.title)
        .filter((title) => title !== targetTitle);
      for (const title of otherTitles) {
        await expect(
          card(rowElement, title).getByRole('button', { name: `Like, ${title}`, exact: true }),
          `${title} keeps its like action`,
        ).toBeVisible();
      }
    } finally {
      await resetFeedbackState(request);
      await removeForYouCatalog(request);
    }
  });
});
