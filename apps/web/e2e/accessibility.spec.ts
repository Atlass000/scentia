import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

const pages = [
  '/',
  '/login',
  '/register',
  '/forgot-password',
  '/confirm-email?userId=00000000-0000-0000-0000-000000000000&token=x',
  '/reset-password?userId=00000000-0000-0000-0000-000000000000&token=x',
  '/finder',
  '/fragrance/tom-ford--oud-wood',
  '/fragrance/evil--xss',
  '/fragrance/does-not-exist',
  '/privacy',
  '/terms',
  '/cookies',
  '/does-not-exist',
];

for (const locale of ['en', 'tr']) {
  test.describe(`language ${locale}`, () => {
    test.use({ storageState: { cookies: [{ name: 'scentia-locale', value: locale, domain: 'localhost', path: '/', expires: -1, httpOnly: false, secure: false, sameSite: 'Lax' }], origins: [] } });

    for (const path of pages) {
      test(`no WCAG A/AA violations on ${path}`, async ({ page }) => {
        await page.goto(path);
        await expect(page.locator('html')).toHaveAttribute('lang', locale);
        const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
        expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
      });
    }
  });
}
