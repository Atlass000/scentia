import { expect, test } from '@playwright/test';

// M4 slice 1: finder and fragrance pages, plus the attacks this slice adds. The API is a mock (e2e/mock-api.mjs).

const pwned = () => (window as unknown as { __pwned?: number }).__pwned;

test('a visitor picks notes, searches and opens a fragrance page', async ({ page }) => {
  await page.goto('/en/finder');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Find a fragrance');
  const submit = page.getByRole('button', { name: 'Find fragrances' });
  await expect(submit).toBeDisabled();

  await page.getByRole('button', { name: 'Oud', exact: true }).click();
  await expect(page.getByText('1 of 4 notes chosen')).toBeVisible();
  await submit.click();

  const result = page.getByRole('link', { name: 'Oud Wood' });
  await expect(result).toBeVisible();
  await expect(page.getByText('100% match')).toBeVisible();
  await result.click();

  await expect(page).toHaveURL(/\/en\/fragrance\/tom-ford--oud-wood$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Oud Wood');
  await expect(page.getByText('by Tom Ford', { exact: true })).toBeVisible();
  await expect(page.getByText('Mystery Note')).toBeVisible();
  await expect(page.getByText('Data: Scento (scento.com)')).toBeVisible();
  const source = page.getByRole('link', { name: 'Open the source page' });
  await expect(source).toHaveAttribute('href', 'https://www.scento.com/perfumes/tom-ford-oud-wood');
  await expect(source).toHaveAttribute('rel', /noopener/);
  await expect(page).toHaveTitle('Oud Wood by Tom Ford | Scentia');
});

test('at most four notes can be chosen and each can be removed again', async ({ page }) => {
  await page.goto('/en/finder');
  for (const name of ['Rose', 'Jasmine', 'Iris', 'Peony']) {
    await page.getByRole('button', { name, exact: true }).click();
  }
  await expect(page.getByText('4 of 4 notes chosen')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Violet', exact: true })).toBeDisabled();
  await page.getByRole('button', { name: 'Remove Rose' }).click();
  await expect(page.getByText('3 of 4 notes chosen')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Violet', exact: true })).toBeEnabled();
});

test('notes can be chosen with the keyboard alone', async ({ page }) => {
  await page.goto('/en/finder');
  const rose = page.getByRole('button', { name: 'Rose', exact: true });
  await rose.focus();
  await page.keyboard.press('Space');
  await expect(rose).toHaveAttribute('aria-pressed', 'true');
  await page.keyboard.press('Enter');
  await expect(rose).toHaveAttribute('aria-pressed', 'false');
});

test('an empty result and a rate limit are explained, not shown as a crash', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Mint', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.getByText('No fragrances found for this combination')).toBeVisible();

  await page.getByRole('button', { name: 'Remove Mint' }).click();
  await page.getByRole('button', { name: 'Lavender', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.locator('main [role=alert]')).toContainText(/too many/i);
});

test('the Turkish finder is in Turkish and the switcher keeps the page', async ({ page }) => {
  await page.goto('/tr/finder');
  await expect(page.locator('html')).toHaveAttribute('lang', 'tr');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Parfüm bul');
  await expect(page.getByRole('button', { name: 'Gül', exact: true })).toBeVisible();
  await page.getByLabel('Dil').selectOption('en');
  await expect(page).toHaveURL(/\/en\/finder$/);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Find a fragrance');
});

test('old language-less addresses redirect to the language-prefixed page', async ({ browser }) => {
  const turkish = await browser.newContext({ locale: 'tr-TR' });
  const page = await turkish.newPage();
  await page.goto('/finder');
  await expect(page).toHaveURL(/\/tr\/finder$/);
  await page.goto('/fragrance/tom-ford--oud-wood');
  await expect(page).toHaveURL(/\/tr\/fragrance\/tom-ford--oud-wood$/);
  await turkish.close();
});

test('unknown languages, fragrances and malformed ids are a 404 page', async ({ request }) => {
  for (const path of ['/xx/finder', '/en/fragrance/does-not-exist', '/en/fragrance/UPPER', '/fragrance/%22%3E%3Cscript%3E']) {
    const response = await request.get(path, { maxRedirects: 0 });
    expect(response.status(), path).toBe(404);
  }
});

test('RT-C1 hostile text from a source is shown as plain text and nothing runs', async ({ page }) => {
  await page.goto('/en/fragrance/evil--xss');
  expect(await page.evaluate(pwned)).toBeUndefined();
  expect(await page.locator('main img, main script').count()).toBe(0);
  await expect(page.getByRole('heading', { level: 1 })).toContainText('<img src=x');
  expect(await page.locator('a[href^="javascript:"]').count()).toBe(0);
  await expect(page.getByRole('link', { name: 'Open the source page' })).toHaveCount(0);
});

test('RT-C2 hostile text in search results is shown as plain text and nothing runs', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Coffee', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.getByRole('link', { name: /<img src=x/ })).toBeVisible();
  expect(await page.evaluate(pwned)).toBeUndefined();
  expect(await page.locator('main img').count()).toBe(0);
});

test('RT-C3 a client cannot choose the page language with a forged header', async ({ request }) => {
  const response = await request.get('/login', { headers: { 'x-locale': 'tr' } });
  expect(await response.text()).toContain('<html lang="en"');
});

test('RT-C4 the language prefix wins over a cookie, and a wrong prefix is not accepted', async ({ browser, baseURL }) => {
  const context = await browser.newContext();
  await context.addCookies([{ name: 'scentia-locale', value: 'tr', url: baseURL! }]);
  const page = await context.newPage();
  await page.goto('/en/finder');
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  expect((await page.request.get('/EN/finder', { maxRedirects: 0 })).status()).toBe(404);
  await context.close();
});

test('search engines get hreflang alternates, a sitemap and robots rules', async ({ page, request }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await expect(page.locator('link[rel="alternate"][hreflang="tr"]')).toHaveAttribute('href', /\/tr\/fragrance\/tom-ford--oud-wood$/);
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', /\/en\/fragrance\/tom-ford--oud-wood$/);

  const sitemap = await (await request.get('/sitemap.xml')).text();
  expect(sitemap).toContain('/en/fragrance/tom-ford--oud-wood');
  expect(sitemap).toContain('/tr/finder');
  const robots = await (await request.get('/robots.txt')).text();
  expect(robots).toContain('Disallow: /api/');
  expect(robots).toContain('Sitemap:');
});
