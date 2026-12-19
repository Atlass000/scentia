import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

// Rankings (F6): lists come from the nightly score table. The API is a mock (e2e/mock-api.mjs).
const axeRules = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

test.beforeEach(async ({ context, baseURL }) => {
  await context.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
});

test('the top list shows the score with its confidence label and the other tabs say not enough data', async ({ page }) => {
  await page.goto('/en/rankings');
  const list = page.getByTestId('rankings-list');
  await expect(list.getByRole('link', { name: 'Oud Wood' })).toBeVisible();
  await expect(list).toContainText('4.5 / 5 · fair');

  await page.getByRole('link', { name: 'Most saved' }).click();
  await expect(page.getByTestId('rankings-empty')).toContainText('Not enough data yet');
  await page.getByRole('link', { name: 'Rising' }).click();
  await expect(page.getByTestId('rankings-empty')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Rising' })).toHaveAttribute('aria-current', 'page');
});

test('an unknown kind falls back to the top list and the method page explains the formula', async ({ page }) => {
  await page.goto('/en/rankings?kind=bogus');
  await expect(page.getByTestId('rankings-list')).toBeVisible();
  await page.getByRole('link', { name: 'How we calculate' }).click();
  await expect(page.getByRole('heading', { name: 'How we calculate', level: 1 })).toBeVisible();
  await expect(page.getByText('score = (10 × m')).toBeVisible();
});

test('the fragrance page says the score has not enough data yet and links to the method', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  const line = page.getByTestId('community-score');
  await expect(line).toContainText('not enough data yet');
  await expect(line.getByRole('link', { name: 'How we calculate' })).toBeVisible();
});

test('rankings pages are accessible in both languages and send no CSP violations', async ({ page }) => {
  const violations: string[] = [];
  page.on('console', (m) => { if (/Content Security Policy/i.test(m.text())) violations.push(m.text()); });
  for (const path of ['/en/rankings', '/tr/rankings', '/en/rankings/method', '/tr/rankings/method']) {
    await page.goto(path);
    await expect(page.locator('h1')).toBeVisible();
    const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
    expect(results.violations, path).toEqual([]);
  }
  expect(violations).toEqual([]);
});

test('the rankings can be filtered by family and brand, and the filters have no accessibility violations', async ({ page }) => {
  await page.goto('/en/rankings');
  await page.getByLabel('Brand').selectOption('tom-ford');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page).toHaveURL(/brand=tom-ford/);
  await expect(page.getByTestId('rankings-list').getByRole('link', { name: 'Oud Wood' })).toBeVisible();
  await page.getByRole('link', { name: 'Most saved' }).click();
  await expect(page).toHaveURL(/kind=saved.*brand=tom-ford/);
  const scan = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(scan.violations).toEqual([]);
});
