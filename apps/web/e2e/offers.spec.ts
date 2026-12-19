import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { signedInContext as signedIn } from './helpers';

// Prices (F7): shops and prices are typed by an admin; visitors see them with their age. The API is a mock (e2e/mock-api.mjs).
const axeRules = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

test.beforeEach(async ({ context, baseURL }) => {
  await context.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
});

test('a visitor sees fresh prices, and a price older than 72 hours is not shown as a number', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  const box = page.getByTestId('offers');
  await expect(box.getByRole('link', { name: /Parfum Evi/ })).toHaveAttribute('href', 'https://parfum-evi.example/oud');
  await expect(box.getByRole('link', { name: /Parfum Evi/ })).toHaveAttribute('rel', 'noopener noreferrer');
  await expect(box).toContainText('8,450.00');
  await expect(box).toContainText('Price checked');
  // The other shop's price is 90 hours old: only the link stays, with the plain "not confirmed" text.
  await expect(box.getByRole('link', { name: /Koku Dukkani/ })).toBeVisible();
  await expect(box).toContainText('price not confirmed');
  await expect(box).not.toContainText('7,900');
  await expect(box).toContainText('does not sell perfume');
});

test('a fragrance without prices has no where-to-buy box, and the how-prices-work page explains the rules', async ({ page }) => {
  await page.goto('/en/fragrance/demo--jasmine');
  await expect(page.getByTestId('offers')).toHaveCount(0);
  await page.goto('/en/prices');
  await expect(page.getByRole('heading', { level: 1, name: 'How prices work' })).toBeVisible();
  await expect(page.getByText('Commission never changes the order.')).toBeVisible();
});

test('price pages are accessible in both languages', async ({ page }) => {
  for (const path of ['/en/prices', '/tr/prices', '/en/fragrance/tom-ford--oud-wood', '/tr/fragrance/tom-ford--oud-wood']) {
    await page.goto(path);
    await expect(page.locator('h1')).toBeVisible();
    const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
    expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`), path).toEqual([]);
  }
});

test('an admin adds a shop and a price, and pausing a shop needs the password', async ({ browser, baseURL }) => {
  const admin = await signedIn(browser, baseURL!, 'admin-1');
  await admin.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const page = await admin.newPage();
  await page.goto('/admin/sellers');
  await expect(page.getByRole('heading', { level: 1, name: 'Shops and prices' })).toBeVisible();
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  await page.getByLabel('Shop name').fill('Nisan Parfum');
  await page.getByLabel('Shop website (https)').fill('https://nisan.example');
  await page.getByRole('button', { name: 'Add shop' }).click();
  await expect(page.getByText('Shop added.')).toBeVisible();
  await expect(page.getByTestId('sellers-list')).toContainText('Nisan Parfum');

  const nisan = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Nisan Parfum' });
  await nisan.getByRole('button', { name: 'Set feed' }).click();
  await nisan.getByLabel(/Feed address/).fill('https://nisan.example/feed.csv');
  await nisan.getByLabel('Password').fill('wrong password');
  await nisan.getByRole('button', { name: 'Save feed' }).click();
  await expect(page.locator('main [role=alert]')).toBeVisible(); // wrong password refused
  await nisan.getByLabel('Password').fill('correct horse battery staple');
  await nisan.getByRole('button', { name: 'Save feed' }).click();
  await expect(page.getByText('Feed saved.')).toBeVisible();
  await expect(nisan.getByTestId('feed-block')).toContainText('https://nisan.example/feed.csv');
  await expect(nisan.getByTestId('feed-block')).toContainText('last run ok: 10 rows');

  await page.getByLabel('Fragrance id').fill('tom-ford--oud-wood');
  await page.getByRole('button', { name: 'Load' }).click();
  await page.getByRole('combobox', { name: 'Shop', exact: true }).selectOption('nisan-parfum');
  await page.getByLabel("Link to the product on the shop's site").fill('https://evil.example/oud');
  await page.getByLabel('Price in TRY').fill('8100');
  await page.getByRole('button', { name: 'Save price' }).click();
  await expect(page.locator('main [role=alert]')).toBeVisible(); // off-site link refused
  await page.getByLabel("Link to the product on the shop's site").fill('https://nisan.example/oud');
  await page.getByRole('button', { name: 'Save price' }).click();
  await expect(page.getByText('Price saved and confirmed now.')).toBeVisible();
  await expect(page.getByTestId('offers-list')).toContainText('Nisan Parfum');

  await page.getByRole('listitem').filter({ hasText: 'Nisan Parfum' }).first().getByRole('button', { name: 'Pause shop' }).click();
  await page.getByLabel('Your password').fill('wrong');
  await page.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await page.getByLabel('Your password').fill('correct horse battery staple');
  await page.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.getByText('Shop status changed.')).toBeVisible();
  await admin.close();
});
