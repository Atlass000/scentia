import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

// Catalog intake (open-data growth): the admin queue and the photo credit line. The API is a mock (e2e/mock-api.mjs).
const axeRules = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

test('a signed-out visitor is sent to log in and a normal user is denied', async ({ page, browser, baseURL }) => {
  await page.goto('/admin/catalog-staging');
  await expect(page).toHaveURL(/\/login/);
  const user = await signedInContext(browser, baseURL!, 'user-1');
  const userPage = await user.newPage();
  await userPage.goto('/admin/catalog-staging');
  await expect(userPage.getByText('You do not have access to this page.')).toBeVisible();
  await expect(userPage.getByRole('heading', { level: 1, name: 'Catalog intake' })).toHaveCount(0);
  await user.close();
});

test('an admin reviews the queue, a wrong password is refused, and approve and reject need the password', async ({ browser, baseURL }) => {
  const admin = await signedInContext(browser, baseURL!, 'admin-1');
  await admin.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const page = await admin.newPage();
  await page.goto('/admin/catalog-staging');
  await expect(page.getByRole('heading', { level: 1, name: 'Catalog intake' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Catalog intake' })).toBeVisible();
  await expect(page.getByText('Wikidata Rose')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Photo: Jane Photographer, CC BY-SA 4.0' })).toHaveAttribute('href', /commons\.wikimedia\.org/);
  await expect(page.getByText('No photo')).toBeVisible();
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  const rose = page.getByRole('listitem').filter({ hasText: 'Wikidata Rose' });
  await rose.getByRole('button', { name: 'Approve' }).click();
  await page.getByLabel('Your password').fill('wrong');
  await page.getByRole('button', { name: 'Confirm approve' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await expect(page.getByText('Wikidata Rose')).toBeVisible();
  await page.getByLabel('Your password').fill('correct horse battery staple');
  await page.getByRole('button', { name: 'Confirm approve' }).click();
  await expect(page.getByText('Approved. The fragrance is now in the catalog.')).toBeVisible();
  await expect(page.getByText('Wikidata Rose')).toHaveCount(0);

  await page.getByRole('listitem').filter({ hasText: 'Plain Cedar' }).getByRole('button', { name: 'Reject' }).click();
  await page.getByLabel('Your password').fill('correct horse battery staple');
  await page.getByRole('button', { name: 'Confirm reject' }).click();
  await expect(page.getByText('Rejected. It will not be imported again.')).toBeVisible();
  await expect(page.getByText('Nothing here.')).toBeVisible();

  await page.getByRole('button', { name: 'Approved' }).click();
  await expect(page.getByRole('button', { name: 'Approved' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByText('Wikidata Rose')).toBeVisible();
  await expect(page.getByText('Old Violet')).toBeVisible();
  await page.getByRole('button', { name: 'Rejected' }).click();
  await expect(page.getByText('Plain Cedar')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Approve', exact: true })).toHaveCount(0);
  await admin.close();
});

test('the admin page shows in Turkish', async ({ browser, baseURL }) => {
  const admin = await signedInContext(browser, baseURL!, 'admin-1');
  await admin.addCookies([
    { name: 'scentia-consent', value: 'all', url: baseURL! },
    { name: 'scentia-locale', value: 'tr', url: baseURL! },
  ]);
  const page = await admin.newPage();
  await page.goto('/admin/catalog-staging');
  await expect(page.getByRole('heading', { level: 1, name: 'Katalog girişi' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Onayla' }).first()).toBeVisible();
  await admin.close();
});

test('the fragrance page credits the photo author and licence, and only when a photo exists', async ({ page }) => {
  await page.goto('/en/fragrance/demo--photo');
  const credit = page.getByTestId('photo-credit').getByRole('link', { name: 'Photo: Jane Photographer, CC BY-SA 4.0' });
  await expect(credit).toHaveAttribute('href', 'https://commons.wikimedia.org/wiki/File:Q1.jpg');
  await expect(credit).toHaveAttribute('rel', /noopener/);
  // The picture is our own copy (same origin), above the credit line, with a real alt text and no inline style.
  const photo = page.getByTestId('fragrance-photo');
  await expect(photo).toHaveAttribute('src', '/api/v1/fragrances/demo--photo/photo');
  await expect(photo).toHaveAttribute('alt', 'Photo of Photo Study by Demo House');
  await expect(photo).toHaveAttribute('width', '480');
  expect(await photo.getAttribute('style')).toBeNull();
  expect(await photo.evaluate((img: HTMLImageElement) => img.complete && img.naturalWidth > 0)).toBe(true);
  expect(await photo.evaluate((img) => new URL((img as HTMLImageElement).src).origin === location.origin)).toBe(true);
  const imageBeforeCredit = await page.evaluate(() => {
    const img = document.querySelector('[data-testid="fragrance-photo"]');
    const credit = document.querySelector('[data-testid="photo-credit"]');
    return !!img && !!credit && !!(img.compareDocumentPosition(credit) & Node.DOCUMENT_POSITION_FOLLOWING);
  });
  expect(imageBeforeCredit).toBe(true);
  await page.goto('/en/fragrance/demo--rose');
  await expect(page.getByTestId('photo-credit')).toHaveCount(0);
  await expect(page.getByTestId('fragrance-photo')).toHaveCount(0);
});
