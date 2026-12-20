import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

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
  expect(await page.locator('main img, main script:not([type="application/ld+json"])').count()).toBe(0);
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
  expect(sitemap).toContain('/en/brands/tom-ford');
  expect(sitemap).toContain('/en/catalog');
  expect(sitemap).not.toContain('evil--xss');
  const robots = await (await request.get('/robots.txt')).text();
  expect(robots).toContain('Disallow: /api/');
  expect(robots).toContain('Sitemap:');
});

// ---- Slice 2: favorites, history, usage, export, plan limits ----


test('a visitor without a session is offered sign-in instead of the favorite button', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await expect(page.getByRole('link', { name: 'Sign in to save favorites' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Save to favorites' })).toHaveCount(0);
});

test('a signed-in user saves and removes a favorite, then sees it on the account page', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'fav-user');
  const page = await context.newPage();
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  const button = page.getByRole('button', { name: 'Save to favorites' });
  await button.click();
  await expect(page.getByRole('button', { name: 'Saved to favorites' })).toHaveAttribute('aria-pressed', 'true');

  await page.goto('/account');
  await expect(page.getByRole('heading', { level: 2, name: 'Favorites' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Oud Wood' })).toBeVisible();
  await page.getByRole('button', { name: 'Remove Oud Wood from favorites' }).click();
  await expect(page.getByText('No favorites yet.')).toBeVisible();
  await context.close();
});

test('the favorites limit is explained', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'limit-user');
  const page = await context.newPage();
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await page.getByRole('button', { name: 'Save to favorites' }).click();
  await expect(page.getByRole('button', { name: 'Saved to favorites' })).toBeVisible();
  await page.goto('/en/fragrance/evil--xss');
  await page.getByRole('button', { name: 'Save to favorites' }).click();
  await expect(page.locator('main [role=alert]')).toContainText("favorites limit");
  await context.close();
});

test('the account page shows plan usage, history, and the data download', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'history-user');
  const page = await context.newPage();
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Oud', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.getByText('1 searches left today.')).toBeVisible();

  await page.goto('/account');
  await expect(page.getByText('Plan: free. Searches today: 1 of 3.')).toBeVisible();
  await expect(page.getByRole('heading', { level: 2, name: 'Search history' })).toBeVisible();
  await expect(page.getByText('1 results')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Download my data' })).toHaveAttribute('href', '/api/v1/me/export');
  await page.getByRole('button', { name: 'Clear history' }).click();
  await expect(page.getByText('No searches yet.')).toBeVisible();
  const download = await page.request.get('/api/v1/me/export');
  expect(download.headers()['content-disposition']).toContain('attachment');
  await context.close();
});

test('plan limits are explained to visitors and to signed-in users', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Sage', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('Create a free account');
  await expect(page.locator('main [role=alert]').getByRole('link', { name: 'Create account' })).toBeVisible();

  await page.getByRole('button', { name: 'Remove Sage' }).click();
  await page.getByRole('button', { name: 'Basil', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('The limit resets tomorrow');
});

test('anonymous search results show the remaining free searches', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Oud', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.getByText('2 free searches left this month. Create a free account to get more.')).toBeVisible();
});

test('RT-L2 favorites of one user are invisible to another and the account page needs a session', async ({ browser, baseURL }) => {
  const a = await signedInContext(browser, baseURL!, 'user-a');
  const pa = await a.newPage();
  await pa.goto('/en/fragrance/tom-ford--oud-wood');
  await pa.getByRole('button', { name: 'Save to favorites' }).click();
  await expect(pa.getByRole('button', { name: 'Saved to favorites' })).toBeVisible();

  const b = await signedInContext(browser, baseURL!, 'user-b');
  const pb = await b.newPage();
  await pb.goto('/account');
  await expect(pb.getByText('No favorites yet.')).toBeVisible();

  const anonymous = await browser.newContext();
  const pc = await anonymous.newPage();
  await pc.goto('/account');
  await expect(pc).toHaveURL(/\/login$/);
  await a.close(); await b.close(); await anonymous.close();
});

test('notes to avoid and filters are sent to the search and the answer shows estimates as estimates', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Oud', exact: true }).click();

  await page.getByText('Notes to avoid (optional)').click();
  await page.getByRole('button', { name: 'Mint', exact: true }).last().click();
  await expect(page.getByText('1 of 10 notes to avoid')).toBeVisible();
  // a note that is wanted cannot also be avoided
  await expect(page.getByRole('button', { name: 'Oud', exact: true }).last()).toBeDisabled();
  await page.getByLabel('Strength').selectOption('strong');
  await page.getByLabel('Season (estimated from notes)').selectOption('autumn');

  const request = page.waitForRequest((r) => r.url().includes('/api/v1/fragrances/search'));
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  const sent = new URL((await request).url());
  expect(sent.searchParams.get('avoid')).toBe('mint');
  expect(sent.searchParams.get('intensity')).toBe('strong');
  expect(sent.searchParams.get('season')).toBe('autumn');

  await expect(page.getByText('Strength: Strong (from concentration)')).toBeVisible();
  await expect(page.getByText('Seasons (estimated from notes): Autumn, Winter')).toBeVisible();
});

test('choosing a note that was marked as avoided removes it from the avoid list', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByText('Notes to avoid (optional)').click();
  await page.getByRole('button', { name: 'Rose', exact: true }).last().click();
  await expect(page.getByText('1 of 10 notes to avoid')).toBeVisible();
  await page.getByRole('button', { name: 'Rose', exact: true }).first().click();
  await expect(page.getByText('0 of 10 notes to avoid')).toBeVisible();
});

test('the fragrance page lists similar fragrances and escapes their text', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await expect(page.getByRole('heading', { name: 'Similar fragrances' })).toBeVisible();
  await expect(page.getByText('Shared notes: Oud')).toBeVisible();
  await expect(page.getByRole('link', { name: /Evil/ })).toBeVisible();
  expect(await page.evaluate(pwned)).toBeUndefined();
});

test('the Turkish finder shows the new filters in Turkish', async ({ page }) => {
  await page.goto('/tr/finder');
  await expect(page.getByText('Kaçınılacak notalar (isteğe bağlı)')).toBeVisible();
  await expect(page.getByLabel('Yoğunluk')).toBeVisible();
});

test('a visitor who used this month\'s free searches is asked to sign up and gets the selection back', async ({ page }) => {
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Rosemary', exact: true }).click();
  await page.getByRole('button', { name: 'Oud', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  const alert = page.locator('main [role=alert]');
  await expect(alert).toContainText("You used this month's free searches");
  await expect(alert.getByRole('link', { name: 'Create account' })).toBeVisible();
  await expect(alert.getByRole('link', { name: 'Sign in' })).toBeVisible();
  await expect(alert).toContainText('kept on this device for 24 hours');

  // Coming back (for example after signing in): the selection is restored, but no search runs on its own.
  await page.reload();
  await expect(page.getByText('Your earlier selection is back.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Remove Rosemary' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Remove Oud' })).toBeVisible();
  await expect(page.locator('main [role=alert]')).toHaveCount(0);

  // It is restored once only.
  await page.reload();
  await expect(page.getByText('Your earlier selection is back.')).toHaveCount(0);
});

test('a small catalog shows the short invitation line', async ({ page }) => {
  await page.goto('/en/catalog');
  await expect(page.getByText('Start exploring', { exact: true })).toBeVisible();
});
