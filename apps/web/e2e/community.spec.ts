import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Browser, type Locator, type Page } from '@playwright/test';
import { signedInContext as signedIn } from './helpers';

// Community (F5): ratings, reviews, nicknames, collections, reports and moderation. The API is a mock (e2e/mock-api.mjs).
const pwned = () => (window as unknown as { __pwned?: number }).__pwned;
// The cookie banner would sit on top of the lower part of the page, so these tests answer it first.
async function signedInContext(browser: Browser, baseURL: string, user: string) {
  const context = await signedIn(browser, baseURL, user);
  await context.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL }]);
  return context;
}

// Stars are visually hidden radios inside labels; people click the label.
const star = (community: Locator, n: number) => community.locator('label').filter({ has: community.page().getByRole('radio', { name: `${n} stars` }) });

const axeRules = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

async function setNickname(page: Page, name: string) {
  await page.getByLabel('Nickname', { exact: true }).fill(name);
  await page.getByRole('button', { name: 'Save nickname' }).click();
  await expect(page.getByText(`You write as ${name}.`)).toBeVisible();
}

test('a visitor sees the summary and is asked to sign in, but gets no write form', async ({ page }) => {
  await page.goto('/en/fragrance/demo--daisy');
  const community = page.getByRole('region', { name: 'Community' });
  await expect(community.getByTestId('community-summary')).toContainText('Not enough ratings yet');
  await expect(community.getByRole('link', { name: 'Sign in to rate and write a review' })).toBeVisible();
  await expect(community.getByRole('radio')).toHaveCount(0);
  await expect(community.getByLabel('Your review')).toHaveCount(0);
});

test('rate, choose a nickname, write a review; the text is shown as text and the page passes axe', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'writer-1');
  const page = await context.newPage();
  await page.goto('/en/fragrance/demo--lilac');
  const community = page.getByRole('region', { name: 'Community' });

  await star(community, 4).click();
  await expect(community.getByRole('radio', { name: '4 stars' })).toBeChecked();
  await setNickname(page, 'ada_writes');

  await community.getByLabel('Your review').fill('Soft and powdery <img src=x onerror="window.__pwned=1"> and it stays all day.');
  await community.getByLabel('Longevity').selectOption('long');
  await community.getByRole('button', { name: 'Send review' }).click();
  await expect(community.getByText('Your review is published.').first()).toBeVisible();

  await page.reload();
  await expect(community.getByRole('listitem').filter({ hasText: 'ada_writes' })).toContainText('<img src=x onerror="window.__pwned=1">');
  await expect(community.getByText('Longevity: Long')).toBeVisible();
  expect(await page.evaluate(pwned)).toBeUndefined();
  const results = await new AxeBuilder({ page }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
  await context.close();
});

test('refusals are explained in the page language', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'writer-2');
  const page = await context.newPage();
  await page.goto('/tr/fragrance/demo--rose');
  const community = page.getByRole('region', { name: 'Topluluk' });
  await community.locator('label').filter({ has: page.getByRole('radio', { name: '5 yıldız' }) }).click();
  await page.getByLabel('Takma ad', { exact: true }).fill('gul_okur');
  await page.getByRole('button', { name: 'Takma adı kaydet' }).click();
  await community.getByLabel('Yorumunuz').fill('Güzel bir koku, bakın www.ornek.com adresine bakın.');
  await community.getByRole('button', { name: 'Yorumu gönder' }).click();
  await expect(community.getByText('Yorumlarda bağlantı ve adres olamaz.')).toBeVisible();
  await context.close();
});

test('a public collection has its own page without e-mail or ids, is kept out of search engines and can be reported', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'curator-1');
  const page = await context.newPage();
  await page.goto('/account');
  const section = page.getByRole('region', { name: 'My collections' });
  await setNickname(page, 'curator_one');
  await section.getByLabel('Name', { exact: true }).fill('Winter picks');
  await section.getByLabel('Description (optional)').fill('Warm things');
  await section.getByLabel('Share on a public page').check();
  await section.getByRole('button', { name: 'Create collection' }).click();
  await expect(section.getByText('Winter picks')).toBeVisible();

  await page.goto('/en/fragrance/tom-ford--oud-wood');
  await page.getByRole('button', { name: 'Add', exact: true }).click();
  await expect(page.getByText('Added to the collection.')).toBeVisible();

  await page.goto('/account');
  await section.getByRole('link', { name: 'Open public page' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Winter picks' })).toBeVisible();
  await expect(page.getByText('Collection by curator_one')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Oud Wood' })).toBeVisible();
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute('content', /noindex/);
  expect(await page.content()).not.toContain('curator-1@example.test');
  const url = page.url();

  const visitorContext = await browser.newContext();
  await visitorContext.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const visitor = await visitorContext.newPage();
  const anonymousView = await visitor.goto(url);
  expect(anonymousView?.status()).toBe(200);
  await visitor.getByRole('button', { name: 'Report' }).click();
  await visitor.getByRole('button', { name: 'Send report' }).click();
  await expect(visitor.getByText('Sign in to report.')).toBeVisible();

  const reader = await signedInContext(browser, baseURL!, 'reader-1');
  const readerPage = await reader.newPage();
  await readerPage.goto(url);
  await readerPage.getByRole('button', { name: 'Report' }).click();
  await readerPage.getByRole('button', { name: 'Send report' }).click();
  await expect(readerPage.getByText('Thank you. A moderator will look at it.')).toBeVisible();
  const results = await new AxeBuilder({ page: readerPage }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  await context.close();
  await reader.close();
  await visitorContext.close();
});

test('a private or unknown collection is a plain 404', async ({ page }) => {
  const response = await page.goto('/en/collections/00000000-0000-4000-8000-000000000000');
  expect(response?.status()).toBe(404);
});

test('a held review waits for a moderator, who needs the password to reject', async ({ browser, baseURL }) => {
  const writer = await signedInContext(browser, baseURL!, 'newbie-1');
  const writerPage = await writer.newPage();
  await writerPage.goto('/en/fragrance/demo--jasmine');
  const community = writerPage.getByRole('region', { name: 'Community' });
  await star(community, 3).click();
  await setNickname(writerPage, 'new_here');
  await community.getByLabel('Your review').fill('Sweet jasmine that I would buy again for evenings.');
  await community.getByRole('button', { name: 'Send review' }).click();
  await expect(community.getByText('Thank you. Your review will appear after a moderator has looked at it.')).toBeVisible();
  await writerPage.reload();
  await expect(community.getByText('Sweet jasmine that I would buy again for evenings.', { exact: true }).locator('xpath=ancestor::li')).toHaveCount(0);

  const admin = await signedInContext(browser, baseURL!, 'admin-1');
  const adminPage = await admin.newPage();
  await adminPage.goto('/admin/moderation');
  await expect(adminPage.getByRole('heading', { level: 1, name: 'Moderation' })).toBeVisible();
  await expect(adminPage.getByText('Sweet jasmine that I would buy again for evenings.')).toBeVisible();
  const results = await new AxeBuilder({ page: adminPage }).withTags(axeRules).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);

  await adminPage.getByRole('button', { name: 'Reject' }).click();
  await adminPage.getByLabel('Your password').fill('not the password');
  await adminPage.getByRole('button', { name: 'Confirm' }).click();
  await expect(adminPage.locator('main [role=alert]')).toContainText('password');
  await adminPage.getByLabel('Your password').fill('correct horse battery staple');
  await adminPage.getByLabel('Reason').selectOption('offtopic');
  await adminPage.getByRole('button', { name: 'Confirm' }).click();
  await expect(adminPage.getByText('Nothing to look at.')).toBeVisible();

  // Items that were hidden (by a moderator or automatically after reports) have their own queue with a way back.
  await adminPage.getByRole('button', { name: 'Hidden' }).click();
  await expect(adminPage.getByRole('button', { name: 'Hidden' })).toHaveAttribute('aria-pressed', 'true');
  await expect(adminPage.getByText('Nothing to look at.')).toBeVisible();

  await writerPage.reload();
  await expect(community.getByText('A moderator did not publish your review.')).toBeVisible();
  await writer.close();
  await admin.close();
});

test('a new public collection waits for a moderator and has no public page until it is approved', async ({ browser, baseURL }) => {
  const owner = await signedInContext(browser, baseURL!, 'held-1');
  const page = await owner.newPage();
  await page.goto('/account');
  const section = page.getByRole('region', { name: 'My collections' });
  await setNickname(page, 'held_curator');
  await section.getByLabel('Name', { exact: true }).fill('Held picks');
  await section.getByLabel('Share on a public page').check();
  await section.getByRole('button', { name: 'Create collection' }).click();
  await expect(section.getByText('Held picks')).toBeVisible();
  await expect(section.getByText('Waiting for a moderator')).toBeVisible();
  await expect(section.getByText('Until then only you can see it.')).toBeVisible();
  await expect(section.getByRole('link', { name: 'Open public page' })).toHaveCount(0);

  const admin = await signedInContext(browser, baseURL!, 'admin-1');
  const adminPage = await admin.newPage();
  await adminPage.goto('/admin/moderation');
  await expect(adminPage.getByText('Held picks')).toBeVisible();
  await adminPage.getByRole('button', { name: 'Approve' }).click();
  await expect(adminPage.getByText('Nothing to look at.')).toBeVisible();

  await page.reload();
  await expect(section.getByRole('link', { name: 'Open public page' })).toBeVisible();
  await owner.close();
  await admin.close();
});
