import { expect, test } from '@playwright/test';

const attr = (page: import('@playwright/test').Page, selector: string, name: string) => page.locator(selector).first().getAttribute(name);

test.describe('head tags', () => {
  test('home page has description, canonical-free social tags and an og image', async ({ page }) => {
    await page.goto('/');
    expect(await attr(page, 'meta[name="description"]', 'content')).toBeTruthy();
    expect(await attr(page, 'meta[property="og:image"]', 'content')).toContain('/og.png');
    expect(await attr(page, 'meta[name="twitter:card"]', 'content')).toBe('summary_large_image');
    expect(await attr(page, 'meta[property="og:site_name"]', 'content')).toBe('Scentia');
  });

  test('fragrance page has canonical, both language alternates, og image and Product data', async ({ page }) => {
    await page.goto('/en/fragrance/tom-ford--oud-wood');
    expect(await attr(page, 'link[rel="canonical"]', 'href')).toContain('/en/fragrance/tom-ford--oud-wood');
    expect(await attr(page, 'link[rel="alternate"][hreflang="tr"]', 'href')).toContain('/tr/fragrance/tom-ford--oud-wood');
    expect(await attr(page, 'link[rel="alternate"][hreflang="en"]', 'href')).toContain('/en/fragrance/tom-ford--oud-wood');
    expect(await attr(page, 'meta[property="og:image"]', 'content')).toContain('/og.png');
    const ld = await page.locator('script[type="application/ld+json"]').first().textContent();
    expect(JSON.parse(ld ?? '{}')['@type']).toBe('Product');
  });

  test('catalog search results are not indexed, the plain list is', async ({ page }) => {
    await page.goto('/en/catalog?q=oud');
    expect(await attr(page, 'meta[name="robots"]', 'content')).toContain('noindex');
    await page.goto('/en/catalog');
    expect(await page.locator('meta[name="robots"]').count()).toBe(0);
  });

  test('legal pages have a description and a canonical without language', async ({ page }) => {
    await page.goto('/privacy');
    expect(await attr(page, 'meta[name="description"]', 'content')).toBeTruthy();
    expect(await attr(page, 'link[rel="canonical"]', 'href')).toMatch(/\/privacy$/);
  });

  test('robots.txt keeps private pages out and points to the sitemap', async ({ request }) => {
    const text = await (await request.get('/robots.txt')).text();
    expect(text).toContain('Disallow: /for-you');
    expect(text).toContain('Disallow: /account');
    expect(text).toContain('Sitemap:');
  });

  test('og image is served', async ({ request }) => {
    const res = await request.get('/og.png');
    expect(res.status()).toBe(200);
    expect(res.headers()['content-type']).toContain('image/png');
  });
});
