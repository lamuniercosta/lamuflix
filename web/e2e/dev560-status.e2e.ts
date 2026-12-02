import { readFileSync } from 'node:fs';
import { expect, test } from '@playwright/test';
import type { components } from '../src/api/types';

type StatusResponse = components['schemas']['StatusResponse'];

interface E2EContext {
  baseURL: string;
  waitBudgetMs: number;
}

function loadContext(): E2EContext {
  const file = process.env.E2E_CONTEXT_FILE;
  if (!file) {
    throw new Error('E2E_CONTEXT_FILE is required; run the suite through npm run e2e');
  }
  return JSON.parse(readFileSync(file, 'utf8')) as E2EContext;
}

const context = loadContext();

test.describe('DEV-560 Status page', () => {
  test('SMOKE-001 (DEV-560) opens /status from the nav and lists the dependency checks', async ({
    page,
    request,
  }) => {
    test.setTimeout(context.waitBudgetMs * 2);
    const apiResponse = await request.get(`${context.baseURL}/api/status`);
    expect(apiResponse.status(), 'the Compose status endpoint is readable').toBe(200);

    await page.goto(context.baseURL);
    // Compare against the response the page rendered, not the probe above: earlier specs leave
    // enrichment running, so a check's last result can change between two GETs.
    const pageStatus = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname === '/api/status' && response.request().method() === 'GET',
    );
    await page.getByRole('link', { name: 'Status' }).click();
    const pageResponse = await pageStatus;
    expect(pageResponse.status(), 'the page status request succeeds').toBe(200);
    const payload = (await pageResponse.json()) as StatusResponse;
    expect(payload.checks.length, 'the API reports dependency checks').toBeGreaterThan(0);

    await expect(page).toHaveURL(/\/status$/);
    await expect(page.getByRole('heading', { name: 'Status', level: 1 })).toBeVisible();
    const list = page.getByRole('list', { name: 'Dependency checks' });
    await expect(list).toBeVisible({ timeout: context.waitBudgetMs });
    const rows = list.getByRole('listitem');
    await expect(rows).toHaveCount(payload.checks.length, { timeout: context.waitBudgetMs });

    for (const check of payload.checks) {
      const row = rows.filter({ hasText: check.name }).first();
      await expect(row, `check ${check.name} is listed`).toBeVisible();
      await expect(row).toContainText(check.summary);
      await expect(row).toContainText(check.fix);
      await expect(row).toContainText(new RegExp(check.state, 'i'));
    }

    console.log(
      `SMOKE-001 pass evidence: ${payload.checks.length} checks listed from GET /api/status on /status`,
    );
  });
});
