import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

// "For you" (recommendation engine slice B). The API is a mock (e2e/mock-api.mjs).
const pwned = () => (window as unknown as { __pwned?: number }).__pwned;

test('a signed-out visitor is sent to sign in', async ({ page }) => {
  await page.goto('/for-you');
  await expect(page).toHaveURL(/\/login$/);
});

test('without favorites the page explains how to get recommendations', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'foryou-empty');
  const page = await context.newPage();
  await page.goto('/for-you');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Recommended for you');
  await expect(page.getByText('Save a few favorites and we will suggest fragrances you may like.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Open the finder' })).toBeVisible();
  await context.close();
});

test('with favorites it lists recommendations, says why, and escapes their text', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'foryou-user');
  const page = await context.newPage();
  const saved = await page.request.put('/api/v1/me/favorites/tom-ford--oud-wood', { headers: { Origin: baseURL! } });
  expect(saved.status()).toBe(204);

  await page.goto('/for-you');
  await expect(page.getByText('Because you saved: Oud Wood')).toBeVisible();
  await expect(page.getByText('Shared notes: Coffee')).toBeVisible();
  await expect(page.getByRole('link', { name: /Evil/ })).toBeVisible();
  expect(await page.evaluate(pwned)).toBeUndefined();
  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
  await context.close();
});

test('the account page links to the recommendations', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'foryou-link');
  const page = await context.newPage();
  await page.goto('/account');
  await page.getByRole('link', { name: 'See fragrances recommended for you' }).click();
  await expect(page).toHaveURL(/\/for-you$/);
  await context.close();
});
