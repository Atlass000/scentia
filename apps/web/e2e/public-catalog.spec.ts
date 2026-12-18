import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

// F3: public catalog and brand pages. The API is a mock (e2e/mock-api.mjs). No sign-in, no finder quota.

const pwned = () => (window as unknown as { __pwned?: number }).__pwned;

test('a visitor browses the catalog without signing in and opens a fragrance', async ({ page }) => {
  await page.goto('/en/catalog');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Fragrance catalog');
  await page.getByLabel('Name or brand').fill('oud');
  await page.getByRole('button', { name: 'Search' }).click();
  await expect(page).toHaveURL(/q=oud/);
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', /noindex/);
  await page.getByRole('link', { name: 'Oud Wood' }).click();
  await expect(page).toHaveURL(/\/en\/fragrance\/tom-ford--oud-wood$/);
});

test('the bare catalog page is indexable and a brand page lists its fragrances', async ({ page }) => {
  await page.goto('/en/catalog');
  await expect(page.locator('meta[name="robots"]')).toHaveCount(0);
  await page.goto('/en/brands');
  await page.getByRole('link', { name: 'Tom Ford' }).click();
  await expect(page).toHaveURL(/\/en\/brands\/tom-ford$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Tom Ford');
  await expect(page.getByRole('link', { name: 'Oud Wood' })).toBeVisible();
});

test('hostile names are shown as text and an unknown brand is a 404', async ({ page }) => {
  await page.goto('/en/catalog?q=evil');
  await expect(page.getByText('Not reviewed yet')).toBeVisible();
  expect(await page.evaluate(pwned)).toBeUndefined();
  const response = await page.goto('/en/brands/no-such-brand');
  expect(response?.status()).toBe(404);
});

test('a fragrance page carries structured data that cannot break out of its tag', async ({ page }) => {
  await page.goto('/en/fragrance/evil--xss');
  const ld = await page.locator('script[type="application/ld+json"]').first().textContent();
  expect(ld).not.toContain('<');
  expect(JSON.parse(ld ?? '{}')['@type']).toBe('Product');
  expect(await page.evaluate(pwned)).toBeUndefined();
});

test('the catalog and brand pages have no accessibility violations', async ({ page }) => {
  for (const path of ['/en/catalog', '/tr/catalog', '/en/brands', '/en/brands/tom-ford']) {
    await page.goto(path);
    const results = await new AxeBuilder({ page }).analyze();
    expect(results.violations, path).toEqual([]);
  }
});
