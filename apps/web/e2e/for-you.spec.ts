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

// F4: taste profile panel and quiz.
const takeQuiz = async (page: import('@playwright/test').Page) => {
  const answer = async (question: string, label: string, last = false) => {
    await page.getByRole('group', { name: question }).getByLabel(label).check();
    await page.getByRole('button', { name: last ? 'See my suggestion' : 'Next' }).click();
  };
  await page.getByRole('button', { name: 'Take the 5-question quiz' }).click();
  await answer('When will you wear it most?', 'Every day');
  await answer('Which season is it for?', 'Winter');
  await answer('Which scents do you like?', 'Woody');
  await answer('Which scents do you dislike?', 'Sweet and warm');
  await answer('How strong should it be?', 'Strong', true);
};

test('a free user can take the quiz but saving asks for a paid plan', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'taste-free');
  const page = await context.newPage();
  await page.goto('/for-you');
  await takeQuiz(page);
  await expect(page.getByText('We filled in the form below from your answers.')).toBeVisible();
  await expect(page.getByRole('button', { name: /Remove Cedarwood/ })).toBeVisible();
  await page.getByRole('button', { name: 'Save profile' }).click();
  await expect(page.getByText('Saving a taste profile is part of the paid plans.').first()).toBeVisible();
  await expect(page.getByRole('link', { name: 'See the plans' })).toBeVisible();
  await context.close();
});

test('a paid user saves a profile and the recommendations say why', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'paid-taste');
  const page = await context.newPage();
  await page.goto('/for-you');
  await takeQuiz(page);
  await page.getByRole('button', { name: 'Save profile' }).click();
  await expect(page.getByText('Your taste profile is saved.')).toBeVisible();
  await expect(page.getByText(/Has notes you like: /)).toBeVisible();
  await expect(page.getByText('Matches the strength you chose (estimated from concentration)')).toBeVisible();

  await page.reload();
  await expect(page.getByRole('button', { name: /Remove Cedarwood/ })).toBeVisible();
  await page.getByRole('button', { name: /Remove Cedarwood/ }).click();
  await expect(page.getByRole('button', { name: /Remove Cedarwood/ })).toHaveCount(0);

  const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  await page.getByRole('button', { name: 'Delete profile' }).click();
  await expect(page.getByText('Your taste profile is deleted.')).toBeVisible();
  await context.close();
});

test('a note cannot be both liked and avoided', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'paid-overlap');
  const page = await context.newPage();
  await page.goto('/for-you');
  await page.getByLabel('Add a note').selectOption({ label: 'Rose' });
  await page.getByRole('button', { name: 'Add to liked' }).click();
  await page.getByLabel('Add a note').selectOption({ label: 'Rose' });
  await page.getByRole('button', { name: 'Add to avoided' }).click();
  await expect(page.getByRole('button', { name: /Remove Rose/ })).toHaveCount(1);
  await expect(page.getByRole('heading', { name: 'Notes you avoid' }).locator('xpath=following-sibling::ul')).toContainText('Rose');
  await context.close();
});
