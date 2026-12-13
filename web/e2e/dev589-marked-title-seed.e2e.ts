import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import type { components } from '../src/api/types';

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
  runtimeDir: string;
  outsideLibrary: {
    tmdbId: number;
    title: string;
  };
  dev589: {
    markedTmdbId: number;
    markedTitle: string;
    candidateTmdbId: number;
    candidateTitle: string;
    candidateReleaseYear: number;
    decoyTmdbId: number;
    decoyTitle: string;
    seedTitle: string;
    expectedReason: string;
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
const proof = context.dev589;
const sectionName = 'Not in your library yet';
const seedTitles = ['Big Buck Bunny', 'Elephants Dream'];
const choiceUrl = `${context.baseURL}/api/recommendations/not-in-library/${String(proof.markedTmdbId)}/choice`;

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

async function visibleTitles(page: Page): Promise<string[]> {
  const section = page.getByRole('region', { name: sectionName });
  await expect(section).toBeVisible({ timeout: context.waitBudgetMs });
  await section.scrollIntoViewIfNeeded();
  return section.getByRole('listitem').getByRole('heading', { level: 3 }).allTextContents();
}

function writeObservations(observations: unknown): void {
  const dir = path.join(context.runtimeDir, 'evidence');
  mkdirSync(dir, { recursive: true });
  writeFileSync(
    path.join(dir, 'dev589-smoke-observations.json'),
    `${JSON.stringify(observations, null, 2)}\n`,
  );
}

test.describe('DEV-589 marked-title seeds in outside-library discovery', () => {
  test('SMOKE-001 (DEV-589) a Liked outside title supplies the second seed for a qualifying candidate', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);

    // arrange: both library seeds watched, baseline discovery row settled
    await markSeedsWatched(request);
    await expect
      .poll(async () => (await discoveryCards()).map((card) => card.title), {
        timeout: context.waitBudgetMs,
      })
      .toContain(context.outsideLibrary.title);

    // arrange: before state, the candidate is absent with one library seed
    const before = await discoveryCards();
    const beforeTitles = before.map((card) => card.title);
    expect(beforeTitles).not.toContain(proof.candidateTitle);
    expect(beforeTitles).toContain(proof.decoyTitle);
    const decoyBefore = before.find((card) => card.title === proof.decoyTitle);
    expect(decoyBefore?.reason).toBe(`Recommended for ${proof.seedTitle}`);
    await page.goto(new URL('/for-you', context.baseURL).href);
    const visibleBefore = await visibleTitles(page);
    expect(visibleBefore).not.toContain(proof.candidateTitle);
    expect(visibleBefore).toContain(proof.decoyTitle);

    // act: mark the outside title Liked and wait for its page-1 recommendations
    const put = await request.put(choiceUrl, { data: { choice: 'liked' } });
    expect(put.status()).toBe(204);
    await expect
      .poll(async () => (await discoveryCards()).map((card) => card.title), {
        timeout: context.waitBudgetMs,
      })
      .toContain(proof.candidateTitle);

    // assert: after state, the candidate appears with the marked title as second seed
    const after = await discoveryCards();
    const candidateAfter = after.find((card) => card.title === proof.candidateTitle);
    expect(candidateAfter?.tmdbId).toBe(proof.candidateTmdbId);
    expect(candidateAfter?.releaseYear).toBe(proof.candidateReleaseYear);
    expect(candidateAfter?.reason).toBe(proof.expectedReason);
    expect(after.map((card) => card.title)).not.toContain(proof.decoyTitle);
    await page.goto(new URL('/for-you', context.baseURL).href);
    const visibleAfter = await visibleTitles(page);
    expect(visibleAfter).toContain(proof.candidateTitle);
    expect(visibleAfter).not.toContain(proof.decoyTitle);

    writeObservations({
      generatedAt: new Date().toISOString(),
      markedTmdbId: proof.markedTmdbId,
      markedTitle: proof.markedTitle,
      before: { titles: visibleBefore, cards: before },
      after: { titles: visibleAfter, cards: after },
    });

    // cleanup: Undo removes the marked rows and the candidate drops out again
    const remove = await request.delete(choiceUrl);
    expect(remove.status()).toBe(204);
    await expect
      .poll(async () => (await discoveryCards()).map((card) => card.title), {
        timeout: context.waitBudgetMs,
      })
      .not.toContain(proof.candidateTitle);
    const restored = await discoveryCards();
    expect(restored.map((card) => card.title)).toContain(proof.decoyTitle);

    // act: re-marking the same title refreshes the page and the candidate returns
    const rePut = await request.put(choiceUrl, { data: { choice: 'liked' } });
    expect(rePut.status()).toBe(204);
    await expect
      .poll(async () => (await discoveryCards()).map((card) => card.title), {
        timeout: context.waitBudgetMs,
      })
      .toContain(proof.candidateTitle);
  });
});
