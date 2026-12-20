import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

// F8: natural-language search on the public catalog page. The API is a mock (e2e/mock-api.mjs).

test('a visitor describes a scent in a sentence and sees what was understood', async ({ page }) => {
  await page.goto('/en/catalog');
  await page.getByLabel('Describe what you want').fill('deep oud without vanilla xyzzy');
  await page.getByRole('button', { name: 'Find' }).click();
  await expect(page).toHaveURL(/ask=/);
  const results = page.getByTestId('ask-results');
  await expect(results.getByText('without Vanilla')).toBeVisible();
  await expect(results.getByText('xyzzy')).toBeVisible();
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', /noindex/);
  await results.getByRole('link', { name: 'Oud Wood' }).click();
  await expect(page).toHaveURL(/\/en\/fragrance\/tom-ford--oud-wood$/);
});

test('a sentence without a note asks for one, and Turkish labels show', async ({ page }) => {
  await page.goto('/en/catalog?ask=something%20for%20summer');
  await expect(page.getByRole('status')).toContainText('Add at least one note');
  await page.goto('/tr/catalog?ask=ud%20ve%20vanilya%20olmas%C4%B1n');
  await expect(page.getByTestId('ask-results').getByText('Vanilya olmasın')).toBeVisible();
});

test('markup in the sentence is shown as text and the page passes the accessibility scan', async ({ page }) => {
  await page.goto(`/en/catalog?ask=${encodeURIComponent('<img src=x onerror=alert(1)> oud xyzzy')}`);
  await expect(page.getByTestId('ask-results')).toBeVisible();
  expect(await page.locator('img[src="x"]').count()).toBe(0);
  const scan = await new AxeBuilder({ page }).analyze();
  expect(scan.violations).toEqual([]);
});

test('the finder page links to the sentence search instead of repeating the box', async ({ page }) => {
  await page.goto('/en/finder');
  expect(await page.getByLabel('Describe what you want').count()).toBe(0);
  await page.getByRole('link', { name: 'Prefer to describe it in a sentence? Search the catalog' }).click();
  await expect(page).toHaveURL(/\/en\/catalog#ask$/);
  await page.getByLabel('Describe what you want').fill('deep oud without vanilla');
  await page.getByRole('button', { name: 'Find' }).click();
  await expect(page.getByTestId('ask-results').getByText('without Vanilla')).toBeVisible();
});

test('a visitor removes one understood part and the reading is redone without it', async ({ page }) => {
  await page.goto('/en/catalog?ask=deep%20oud%20without%20vanilla');
  const results = page.getByTestId('ask-results');
  await expect(results.getByText('without Vanilla')).toBeVisible();
  await results.getByRole('link', { name: 'Remove without Vanilla' }).click();
  await expect(page).toHaveURL(/skip=-note%3Avanilla/);
  await expect(results.getByText('without Vanilla')).toHaveCount(0);
  await expect(results.getByRole('listitem').filter({ hasText: 'Note: Oud' }).first()).toBeVisible();
});

test('a sentence with only a season suggests notes and a click adds the note to the sentence', async ({ page }) => {
  await page.goto('/en/catalog?ask=something%20for%20summer');
  const box = page.getByTestId('ask-suggestions');
  await expect(box.getByRole('heading', { name: 'Try adding a note' })).toBeVisible();
  await box.getByRole('link', { name: 'Bergamot' }).click();
  await expect(page).toHaveURL(/ask=something\+for\+summer\+Bergamot/);
});
