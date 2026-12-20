import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { fakeTurnstile, signedInContext } from './helpers';

const pages = [
  '/',
  '/login',
  '/register',
  '/unsubscribe',
  '/forgot-password',
  '/confirm-email?userId=00000000-0000-0000-0000-000000000000&token=x',
  '/reset-password?userId=00000000-0000-0000-0000-000000000000&token=x',
  '/finder',
  '/pricing',
  '/fragrance/tom-ford--oud-wood',
  '/fragrance/evil--xss',
  '/fragrance/demo--photo',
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
        await fakeTurnstile(page);
        await page.goto(path);
        await expect(page.locator('html')).toHaveAttribute('lang', locale);
        const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
        expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
      });
    }
  });
}

test('no WCAG A/AA violations on the account page with favorites and history', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'axe-user');
  const page = await context.newPage();
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await page.getByRole('button', { name: 'Save to favorites' }).click();
  await page.goto('/en/finder');
  await page.getByRole('button', { name: 'Oud', exact: true }).click();
  await page.getByRole('button', { name: 'Find fragrances' }).click();
  await expect(page.getByText('Oud Wood').first()).toBeVisible();
  for (const path of ['/en/fragrance/tom-ford--oud-wood', '/account']) {
    await page.goto(path);
    await expect(page.locator('main')).not.toBeEmpty();
    if (path === '/account') await expect(page.getByRole('heading', { level: 2, name: 'Favorites' })).toBeVisible();
    const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
    expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`), path).toEqual([]);
  }
  await context.close();
});
