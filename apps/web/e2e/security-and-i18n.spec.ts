import { expect, test } from '@playwright/test';

test('every page carries a nonce-based CSP without inline scripts allowed', async ({ request }) => {
  for (const path of ['/', '/login', '/en/finder', '/en/fragrance/tom-ford--oud-wood', '/does-not-exist']) {
    const response = await request.get(path);
    const csp = response.headers()['content-security-policy'] ?? '';
    const scriptSrc = csp.split(';').map((d) => d.trim()).find((d) => d.startsWith('script-src')) ?? '';
    expect(scriptSrc, path).toMatch(/'nonce-[A-Za-z0-9+/=]+'/);
    expect(scriptSrc, path).not.toContain("'unsafe-inline'");
    expect(scriptSrc, path).not.toContain("'unsafe-eval'");
    expect(csp, path).toContain("frame-ancestors 'none'");
  }
});

test('the nonce changes on every request', async ({ request }) => {
  const nonce = async () => /'nonce-([^']+)'/.exec((await request.get('/')).headers()['content-security-policy'] ?? '')?.[1];
  expect(await nonce()).not.toEqual(await nonce());
});

test('English is the default and the browser language selects Turkish', async ({ browser }) => {
  const german = await browser.newContext({ locale: 'de-DE' });
  const dePage = await german.newPage();
  await dePage.goto('/');
  await expect(dePage.locator('html')).toHaveAttribute('lang', 'en');
  await german.close();

  const turkish = await browser.newContext({ locale: 'tr-TR' });
  const trPage = await turkish.newPage();
  await trPage.goto('/');
  await expect(trPage.locator('html')).toHaveAttribute('lang', 'tr');
  await turkish.close();
});

test('the language switcher changes the page and is remembered', async ({ page }) => {
  await page.goto('/login');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Sign in');
  await page.getByLabel('Language').selectOption('tr');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Giriş yap');
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('lang', 'tr');
});

test('the skip link is the first focusable element and moves focus to the content', async ({ page }) => {
  await page.goto('/');
  await page.keyboard.press('Tab');
  const skip = page.getByRole('link', { name: 'Skip to content' });
  await expect(skip).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/#content$/);
});
