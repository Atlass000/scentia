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

test('price history is worded as prices we saw, shows nothing more while it is still building, and never promises a deal', async ({ page }) => {
  await page.goto('/en/fragrance/tom-ford--oud-wood');
  const history = page.getByTestId('offers').getByTestId('price-history');
  await expect(history.first()).toContainText('Lowest in the last 30 days among prices we saw: TRY 8,200.00');
  await expect(history.first()).toContainText('Highest in the last 90 days among prices we saw: TRY 8,900.00');
  await expect(history.nth(1)).toHaveText('Price history is still building.');
  // The shop whose price is hidden shows no history at all.
  await expect(history).toHaveCount(2);
  const text = (await page.getByTestId('offers').innerText()).toLowerCase();
  for (const word of ['discount', 'lowest ever', 'deal', 'you save', 'was ']) expect(text).not.toContain(word);
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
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

test("an admin reviews a close match with the password, revokes a rule, and switches a shop's price history on only with a note", async ({ browser, baseURL }) => {
  const admin = await signedIn(browser, baseURL!, 'admin-1');
  await admin.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const page = await admin.newPage();
  await page.goto('/admin/sellers');

  // History: Parfum Evi has a recorded answer and is kept; Koku Dukkani has no note, so it cannot be switched on.
  const evi = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Parfum Evi' });
  await expect(evi.getByTestId('history-block')).toContainText('Price history: kept');
  const koku = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Koku Dukkani' });
  await expect(koku.getByTestId('history-block')).toContainText('Add the shop with a note');
  await expect(koku.getByRole('button', { name: 'Keep price history' })).toHaveCount(0);
  await page.getByLabel('Shop name').fill('Nota Parfum');
  await page.getByLabel('Shop website (https)').fill('https://nota.example');
  await page.getByLabel(/^Note: where the shop/).fill('Written yes: docs/INTEGRATIONS.md');
  await page.getByRole('button', { name: 'Add shop' }).click();
  const nota = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Nota Parfum' });
  await nota.getByRole('button', { name: 'Keep price history' }).click();
  await nota.getByLabel('Your password').fill('wrong');
  await nota.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await nota.getByLabel('Your password').fill('correct horse battery staple');
  await nota.getByRole('button', { name: 'Confirm' }).click();
  await expect(page.getByText('Price history setting saved.')).toBeVisible();
  await expect(nota.getByTestId('history-block')).toContainText('Price history: kept');

  // The review queue.
  await page.getByRole('button', { name: 'Matches to review' }).click();
  await expect(page.getByRole('heading', { name: 'Matches to review' })).toBeVisible();
  const row = page.getByTestId('matches-list').getByRole('listitem').first();
  await expect(row).toContainText('Tom Ford Oud Wood EDT');
  await expect(row).toContainText('confidence 0.75');
  await expect(row).toContainText('concentration differs');
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  await row.getByRole('button', { name: 'Link to the chosen fragrance' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('Choose one of the options first.');
  await row.getByLabel(/Tom Ford Oud Wood EDP/).check();
  await page.getByLabel('Your password').fill('wrong');
  await row.getByRole('button', { name: 'Link to the chosen fragrance' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await page.getByLabel('Your password').fill('correct horse battery staple');
  await row.getByRole('button', { name: 'Link to the chosen fragrance' }).click();
  await expect(page.getByText('Linked. The next feed run uses this rule.')).toBeVisible();
  await expect(page.getByTestId('matches-list')).toContainText('Nothing to review.');
  await expect(page.getByTestId('rules-list')).toContainText('Tom Ford Oud Wood EDT · 50 ml → Tom Ford Oud Wood EDP');

  const rule = page.getByTestId('rules-list').getByRole('listitem').filter({ hasText: 'Dior Sauvage' });
  await page.getByLabel('Your password').fill('correct horse battery staple');
  await rule.getByRole('button', { name: 'Revoke' }).click();
  await expect(page.getByText('Rule revoked and its price removed.')).toBeVisible();
  await expect(page.getByTestId('rules-list')).not.toContainText('Dior Sauvage');
  await admin.close();
});

test("an admin edits a shop's permission note and retracts a wrong price point, both with the password", async ({ browser, baseURL }) => {
  const admin = await signedIn(browser, baseURL!, 'admin-1');
  await admin.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const page = await admin.newPage();
  await page.goto('/admin/sellers');

  // Koku Dukkani has no note, so history cannot be switched on; a saved note makes the switch appear, and history stays off.
  const koku = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Koku Dukkani' });
  await expect(koku.getByTestId('note-block')).toContainText('No note yet');
  await koku.getByRole('button', { name: 'Edit note' }).click();
  await koku.getByLabel(/^Note: where the shop/).fill('Written yes: docs/INTEGRATIONS.md');
  await koku.getByLabel('Your password').fill('wrong');
  await koku.getByRole('button', { name: 'Save note' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await koku.getByLabel('Your password').fill('correct horse battery staple');
  await koku.getByRole('button', { name: 'Save note' }).click();
  await expect(page.getByText('Note saved. Price history was not changed.')).toBeVisible();
  await expect(koku.getByTestId('note-block')).toContainText('Written yes: docs/INTEGRATIONS.md');
  await expect(koku.getByTestId('history-block')).toContainText('Price history: not kept');
  await expect(koku.getByRole('button', { name: 'Keep price history' })).toBeVisible();

  // A note cannot be removed while history is kept.
  const evi = page.getByTestId('sellers-list').getByRole('listitem').filter({ hasText: 'Parfum Evi' });
  await evi.getByRole('button', { name: 'Edit note' }).click();
  await evi.getByLabel(/^Note: where the shop/).fill('');
  await evi.getByLabel('Your password').fill('correct horse battery staple');
  await evi.getByRole('button', { name: 'Save note' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('Stop keeping price history first');

  // Retract a wrong point.
  await page.getByLabel('Fragrance id').fill('tom-ford--oud-wood');
  await page.getByRole('button', { name: 'Load' }).click();
  const points = page.getByTestId('points-list');
  const wrong = points.getByRole('listitem').filter({ hasText: '· 50 TRY' });
  await wrong.getByRole('button', { name: 'Retract point' }).click();
  await wrong.getByLabel('Your password').fill('wrong');
  await wrong.getByRole('button', { name: 'Confirm retract' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('password');
  await wrong.getByLabel('Your password').fill('correct horse battery staple');
  await wrong.getByRole('button', { name: 'Confirm retract' }).click();
  await expect(page.getByText('Price point retracted.')).toBeVisible();
  await expect(points.getByRole('listitem').filter({ hasText: '· 50 TRY' })).toContainText('retracted');
  await expect(points.getByRole('listitem').filter({ hasText: '· 50 TRY' }).getByRole('button')).toHaveCount(0);
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
  await admin.close();
});
