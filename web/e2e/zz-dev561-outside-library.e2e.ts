import { readFileSync } from 'node:fs';
import { expect, test, type APIRequestContext } from '@playwright/test';
import type { components } from '../src/api/types';

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  outsideLibrary: {
    tmdbId: number;
    title: string;
    releaseYear: number;
    reason: string;
  };
}

type OutsideLibraryCard = components['schemas']['OutsideLibraryRecommendationResponseDto'];
type OutsideLibraryResponse = components['schemas']['OutsideLibraryRecommendationsResponseDto'];

function loadContext(): E2EContext {
  const file = process.env.E2E_CONTEXT_FILE;
  if (!file) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(file, 'utf8')) as E2EContext;
}

const context = loadContext();
const fixture = context.outsideLibrary;
const seedTitles = ['Big Buck Bunny', 'Elephants Dream'];

async function markSeedsWatched(request: APIRequestContext): Promise<void> {
  const response = await request.get(
    `${context.baseURL}/api/movies?sort=Title&direction=Ascending&page=1&pageSize=100`,
  );
  expect(response.ok()).toBe(true);
  const browse = (await response.json()) as { items: Array<{ id: number; title: string }> };
  for (const title of seedTitles) {
    const movie = browse.items.find((item) => item.title === title);
    expect(movie, `${title} is available as a discovery seed`).toBeDefined();
    const marked = await request.post(`${context.baseURL}/api/movies/${String(movie?.id)}/watched`);
    expect([200, 204, 409]).toContain(marked.status());
  }
}

async function discoveryCards(): Promise<OutsideLibraryCard[]> {
  const response = await fetch(`${context.baseURL}/api/recommendations/not-in-library`);
  expect(response.status).toBe(200);
  return ((await response.json()) as OutsideLibraryResponse).items;
}

test.describe('DEV-561 outside-library discovery', () => {
  test('SMOKE-001 (DEV-561) Explore shows Explore picks with title, two-seed reason and TMDb link', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);

    // arrange: make two local library movies eligible seeds for the seeded candidate
    await markSeedsWatched(request);

    // arrange: the local seeded recommendation rows must be observable through the read route
    await expect
      .poll(async () => (await discoveryCards()).map((card) => card.title), {
        timeout: context.waitBudgetMs,
      })
      .toContain(fixture.title);

    const card = (await discoveryCards()).find((item) => item.title === fixture.title);
    expect(card?.reason).toBe(fixture.reason);
    expect(card?.reason).toMatch(/Big Buck Bunny.*Elephants Dream/);

    // act: open the Explore route from the browser
    await page.goto(new URL('/explore', context.baseURL).href);
    const section = page.getByRole('region', { name: 'Explore picks' });

    // assert: SMOKE-001 visible section and its Explore picks heading
    await expect(section).toBeVisible({ timeout: context.waitBudgetMs });
    await expect(section.getByRole('heading', { level: 2, name: 'Explore picks' })).toBeVisible();
    const discoveryCard = section.getByRole('listitem').filter({ hasText: fixture.title });
    await discoveryCard.scrollIntoViewIfNeeded();
    await expect(discoveryCard.getByRole('heading', { level: 3 })).toHaveText(fixture.title);
    await expect(discoveryCard.getByText(fixture.reason)).toBeVisible();

    // assert: SMOKE-003 title choice buttons, safe new-tab link and day-verified credit
    const link = discoveryCard.getByRole('link', {
      name: `View ${fixture.title} on TMDB (opens in a new tab)`,
    });
    await expect(link).toHaveAttribute(
      'href',
      `https://www.themoviedb.org/movie/${fixture.tmdbId}`,
    );
    await expect(link).toHaveAttribute('target', '_blank');
    await expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    await expect(discoveryCard.getByRole('button')).toHaveCount(3);
    for (const label of ['👍 Liked it', '✓ Watched it', '✕ Not interested']) {
      await expect(
        discoveryCard.getByRole('button', { name: `${label} ${fixture.title}` }),
      ).toBeVisible();
    }
    expect(await discoveryCard.getByRole('link').count()).toBe(1);
    const hrefs = await section
      .getByRole('link')
      .evaluateAll((nodes) => nodes.map((node) => node.getAttribute('href') ?? ''));
    expect(hrefs.every((href) => href.startsWith('https://www.themoviedb.org/'))).toBe(true);
    await expect(
      section.getByText(/not endorsed, certified, or otherwise approved by TMDB/),
    ).toBeVisible();
  });

  test('SMOKE-002 (DEV-561) an empty paged response renders the no-picks empty state with toolbar and pagination summary', async ({
    page,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);
    await page.route(/\/api\/recommendations\/not-in-library(?:\?|$)/, (route) =>
      route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items: [],
          page: 1,
          pageSize: 20,
          totalCount: 0,
          facets: { seeds: [], decades: [] },
        }),
      }),
    );

    await page.goto(new URL('/explore', context.baseURL).href);

    const section = page.getByRole('region', { name: 'Explore picks' });
    await expect(section).toBeVisible({ timeout: context.waitBudgetMs });
    await expect(
      section.getByText(
        'No picks yet \u2014 like or watch more films in your library, then check back.',
      ),
    ).toBeVisible();
    await expect(section.getByText('0 picks from TMDB')).toBeVisible();
    await expect(section.getByText('Showing 0\u20130 of 0')).toBeVisible();
  });
});
