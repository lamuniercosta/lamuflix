import { readFileSync } from 'node:fs';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import type { components } from '../src/api/types';

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  outsideLibrary: {
    tmdbId: number;
    title: string;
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
const sectionName = 'Not in your library yet';
const seedTitles = ['Big Buck Bunny', 'Elephants Dream'];
const choiceUrl = `${context.baseURL}/api/recommendations/not-in-library/${String(fixture.tmdbId)}/choice`;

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

async function resetChoice(request: APIRequestContext): Promise<void> {
  const response = await request.delete(choiceUrl);
  expect(response.status()).toBe(204);
}

async function discoveryCards(): Promise<OutsideLibraryCard[]> {
  const response = await fetch(`${context.baseURL}/api/recommendations/not-in-library`);
  expect(response.status).toBe(200);
  return ((await response.json()) as OutsideLibraryResponse).items;
}

async function visibleTitles(page: Page): Promise<string[]> {
  const section = page.getByRole('region', { name: sectionName });
  await expect(section).toBeVisible({ timeout: context.waitBudgetMs });
  await section.scrollIntoViewIfNeeded();
  return section.getByRole('listitem').getByRole('heading', { level: 3 }).allTextContents();
}

async function openForYouWithFixture(page: Page, request: APIRequestContext): Promise<void> {
  await resetChoice(request);
  await markSeedsWatched(request);
  await expect
    .poll(async () => (await discoveryCards()).map((card) => card.title), {
      timeout: context.waitBudgetMs,
    })
    .toContain(fixture.title);
  await page.goto(new URL('/for-you', context.baseURL).href);
  await expect
    .poll(async () => visibleTitles(page), { timeout: context.waitBudgetMs })
    .toContain(fixture.title);
}

test.describe('DEV-588 outside-library choice and Undo', () => {
  test('SMOKE-001 (DEV-588) Liked it hides the card and shows the Undo notice below the heading', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);

    // arrange: a fresh choice-free row with the fixture card
    await openForYouWithFixture(page, request);
    const section = page.getByRole('region', { name: sectionName });
    const card = section.getByRole('listitem').filter({ hasText: fixture.title });

    // act: mark the fixture card as liked
    await card.getByRole('button', { name: `👍 Liked it ${fixture.title}` }).click();

    // assert: optimistic removal, exact notice, and placement directly below the heading
    await expect(card).toHaveCount(0);
    await expect(
      section.locator('.outside-library-header + .outside-library-notice'),
    ).toContainText(`Marked ${fixture.title} as liked · Undo`);
    await expect
      .poll(async () => (await discoveryCards()).map((item) => item.title), {
        timeout: context.waitBudgetMs,
      })
      .not.toContain(fixture.title);

    // cleanup: the next scenario starts with its own choice-free row
    await resetChoice(request);
  });

  test('SMOKE-002 (DEV-588) Undo restores the prior position and removes the replacement after refetch', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);

    // arrange: capture the original order before marking
    await openForYouWithFixture(page, request);
    const section = page.getByRole('region', { name: sectionName });
    const originalOrder = await visibleTitles(page);
    const originalIndex = originalOrder.indexOf(fixture.title);
    expect(originalIndex).toBeGreaterThanOrEqual(0);

    // act: mark a row title, then undo while its notice is still active
    const card = section.getByRole('listitem').filter({ hasText: fixture.title });
    await card.getByRole('button', { name: `✓ Watched it ${fixture.title}` }).click();
    await expect(
      section.locator('.outside-library-header + .outside-library-notice'),
    ).toContainText(`Marked ${fixture.title} as watched · Undo`);
    await expect(card).toHaveCount(0);
    await expect
      .poll(async () => (await discoveryCards()).map((item) => item.title), {
        timeout: context.waitBudgetMs,
      })
      .not.toContain(fixture.title);

    await section.getByRole('button', { name: 'Undo' }).click();

    // assert: the notice is consumed and the row settles back to the original order
    await expect(section.getByRole('button', { name: 'Undo' })).toHaveCount(0);
    await expect
      .poll(async () => visibleTitles(page), { timeout: context.waitBudgetMs })
      .toEqual(originalOrder);
    await expect
      .poll(async () => (await discoveryCards()).map((item) => item.title), {
        timeout: context.waitBudgetMs,
      })
      .toContain(fixture.title);
    expect(originalOrder[originalIndex]).toBe(fixture.title);
  });
});
