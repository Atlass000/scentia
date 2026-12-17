import { expect, test } from '@playwright/test';
import { fakeTurnstile, signedInContext } from './helpers';

test('the account page shows the invite code and the user can redeem a friend code', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'ref-user');
  const page = await context.newPage();
  await page.goto('/account');
  await expect(page.getByRole('heading', { level: 2, name: 'Invite friends' })).toBeVisible();
  await expect(page.getByTestId('ref-code')).toHaveText('ABCD2345');

  await page.getByLabel('Have an invite code?').fill('nope1234');
  await page.getByRole('button', { name: 'Use code' }).click();
  await expect(page.getByRole('alert').filter({ hasText: 'does not exist' })).toBeVisible();

  await page.getByLabel('Have an invite code?').fill('GOOD2345');
  await page.getByRole('button', { name: 'Use code' }).click();
  await expect(page.getByText('Code accepted', { exact: false })).toBeVisible();
  await expect(page.getByText('Your reward arrives after your first search.')).toBeVisible();
  await context.close();
});

test('a code in an invite link is kept and prefilled after sign-in, and junk is ignored', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'ref-link');
  const page = await context.newPage();
  await fakeTurnstile(page);
  await page.goto('/register?ref=%3Cscript%3E');
  expect(await page.evaluate(() => window.localStorage.getItem('scentia-ref'))).toBeNull();
  await page.goto('/register?ref=good2345');
  await page.waitForFunction(() => window.localStorage.getItem('scentia-ref') === 'GOOD2345');
  await page.goto('/account');
  await expect(page.getByLabel('Have an invite code?')).toHaveValue('GOOD2345');
  await context.close();
});

test('the account page lets the user switch marketing e-mail on and off', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'mkt-user');
  const page = await context.newPage();
  await page.goto('/account');
  const box = page.getByLabel(/news and launch e-mails/);
  await expect(box).not.toBeChecked();
  await box.check();
  await page.reload();
  await expect(page.getByLabel(/news and launch e-mails/)).toBeChecked();
  await page.getByLabel(/news and launch e-mails/).uncheck();
  await page.reload();
  await expect(page.getByLabel(/news and launch e-mails/)).not.toBeChecked();
  await context.close();
});
