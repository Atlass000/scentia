import { expect, test } from '@playwright/test';
import { fakeTurnstile } from './helpers';

// M3 Red Team: attacks against the web app. Each must fail.

test('RT-W1 a parser-inserted script without the nonce does not run (CSP)', async ({ page }) => {
  await page.goto('/');
  const refused: string[] = [];
  page.on('console', (m) => {
    if (m.text().includes('Content Security Policy')) refused.push(m.text());
  });
  // document.write creates a parser-inserted script, which is what a real injection looks like.
  await page.evaluate(() => {
    document.open();
    document.write('<script>window.__pwned = true</script>');
    document.close();
  });
  await page.waitForTimeout(500);
  expect(refused.some((t) => t.includes('script-src'))).toBe(true);
  expect(await page.evaluate(() => (window as unknown as { __pwned?: boolean }).__pwned)).toBeUndefined();
});

test('RT-W2 markup in a URL segment is shown as text, never executed', async ({ page }) => {
  const payload = '"><img src=x onerror=window.__pwned=1><script>window.__pwned=1</script>';
  await page.goto(`/fragrance/${encodeURIComponent(payload)}`);
  expect(await page.evaluate(() => (window as unknown as { __pwned?: number }).__pwned)).toBeUndefined();
  expect(await page.locator('main img').count()).toBe(0);
});

test('RT-W3 a forged language cookie cannot inject into the page', async ({ browser, baseURL }) => {
  const context = await browser.newContext();
  await context.addCookies([{ name: 'scentia-locale', value: '"><script>alert(1)</script>', url: baseURL! }]);
  const page = await context.newPage();
  await page.goto('/');
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  expect(await page.locator('html').getAttribute('dir')).toBe('ltr');
  await context.close();
});

test('RT-W4 a long Accept-Language header is handled and a huge one is refused, never a 500', async ({ request }) => {
  const huge = await request.get('/', { headers: { 'Accept-Language': 'x'.repeat(60_000) } });
  expect([200, 431]).toContain(huge.status());
  const header = Array.from({ length: 300 }, (_, i) => `x${i};q=0.${i % 9}`).join(',');
  const response = await request.get('/', { headers: { 'Accept-Language': header } });
  expect(response.status()).toBe(200);
  expect(await response.text()).toContain('lang="en"');
});

test('RT-W5 framing, sniffing and referrer protections are present', async ({ request }) => {
  const headers = (await request.get('/login')).headers();
  expect(headers['x-frame-options']).toBe('DENY');
  expect(headers['x-content-type-options']).toBe('nosniff');
  expect(headers['referrer-policy']).toBe('strict-origin-when-cross-origin');
  expect(headers['strict-transport-security']).toContain('max-age=');
  expect(headers['x-powered-by']).toBeUndefined();
});

test('RT-W6 the page loads nothing from other origins', async ({ page }) => {
  const foreign: string[] = [];
  page.on('request', (r) => {
    if (!r.url().startsWith('http://localhost') && !r.url().startsWith('data:')) foreign.push(r.url());
  });
  await fakeTurnstile(page);
  for (const path of ['/', '/login', '/en/finder', '/en/fragrance/tom-ford--oud-wood', '/privacy']) {
    await page.goto(path);
  }
  expect(foreign).toEqual([]);
  // The sign-up page may load the bot check from Cloudflare, and nothing else.
  await page.goto('/register');
  await page.waitForLoadState('networkidle');
  expect(foreign.every((url) => url.startsWith('https://challenges.cloudflare.com/turnstile/'))).toBe(true);
});
