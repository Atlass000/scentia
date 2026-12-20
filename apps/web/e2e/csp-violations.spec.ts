import { expect, test } from '@playwright/test';
import { fakeTurnstile } from './helpers';

// The CSP has no 'unsafe-inline' for styles: every page must render without a single violation.
const pages = ['/', '/login', '/register', '/finder', '/pricing', '/privacy', '/terms', '/cookies', '/fragrance/tom-ford--oud-wood', '/fragrance/demo--photo', '/does-not-exist'];

for (const path of pages) {
  test(`no CSP violations on ${path}`, async ({ page }) => {
    const violations: string[] = [];
    page.on('console', (m) => {
      if (/content security policy/i.test(m.text())) violations.push(m.text());
    });
    await page.addInitScript(() => {
      document.addEventListener('securitypolicyviolation', (e) => console.error(`Content Security Policy: ${e.violatedDirective} ${e.blockedURI}`));
    });
    await fakeTurnstile(page);
    await page.goto(path);
    await page.waitForLoadState('networkidle');
    expect(violations).toEqual([]);
  });
}

test('the style policy has no unsafe-inline', async ({ request }) => {
  const csp = (await request.get('/')).headers()['content-security-policy'] ?? '';
  const styleSrc = csp.split(';').map((d) => d.trim()).find((d) => d.startsWith('style-src')) ?? '';
  expect(styleSrc).not.toContain('unsafe-inline');
  expect(styleSrc).toContain("'nonce-");
});
