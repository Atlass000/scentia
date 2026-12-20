import { expect, test } from '@playwright/test';

// Mobile layout rules from the 2026-12-20 site audit: no sideways scroll, 44 px targets in header and footer,
// the fragrance title aligned with the page gutter, and one label style in forms.
test.use({ viewport: { width: 390, height: 844 } });

test.beforeEach(async ({ context, baseURL }) => {
  await context.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
});

for (const path of ['/en/finder', '/en/catalog', '/en/rankings', '/register', '/en/fragrance/tom-ford--oud-wood']) {
  test(`${path} does not scroll sideways and header and footer links are at least 44 px`, async ({ page }) => {
    await page.goto(path);
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
    expect(overflow).toBeLessThanOrEqual(0);
    const small = await page.evaluate(() => {
      const boxes = [...document.querySelectorAll('header a, footer a')].map((a) => a.getBoundingClientRect());
      return boxes.filter((b) => b.width > 0 && (b.height < 43.5 || b.width < 43.5)).length;
    });
    expect(small).toBe(0);
  });
}

test('the fragrance title starts at the page gutter on a phone', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  const left = await page.getByRole('heading', { level: 1 }).evaluate((h) => h.getBoundingClientRect().left);
  expect(left).toBeLessThanOrEqual(24);
});

test('form labels use sentence case styling, not small capitals', async ({ page }) => {
  await page.goto('/register');
  const transform = await page.getByText('Date of birth', { exact: false }).first().evaluate((el) => getComputedStyle(el).textTransform);
  expect(transform).toBe('none');
});

test('the finder offers the sentence search as one link', async ({ page }) => {
  await page.goto('/en/finder');
  await expect(page.getByRole('link', { name: /Search the catalog/ })).toBeVisible();
});
