import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

async function signIn(page: import('@playwright/test').Page, email: string) {
  await page.goto('/login');
  await page.getByLabel('E-mail').fill(email);
  await page.getByLabel('Password').fill('whatever-password-123');
  await page.getByRole('button', { name: 'Sign in' }).click();
}

test('after the password the user is asked for a code, and only the right code gets in', async ({ page }) => {
  await signIn(page, 'tf-verify@example.test');
  await expect(page).toHaveURL(/\/two-factor$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Two-step verification' })).toBeVisible();

  await page.getByLabel('6-digit code').fill('000000');
  await page.getByRole('button', { name: 'Verify' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('not correct');

  await page.getByLabel('6-digit code').fill('123456');
  await page.getByRole('button', { name: 'Verify' }).click();
  await expect(page).toHaveURL(/\/account$/);
});

test('a recovery code can be used instead of the app', async ({ page }) => {
  await signIn(page, 'tf-verify@example.test');
  await page.getByRole('button', { name: /lost my device/ }).click();
  await page.getByLabel('Recovery code').fill('ABCD-EFGH-JKMN-PQ01');
  await page.getByRole('button', { name: 'Verify' }).click();
  await expect(page).toHaveURL(/\/account$/);
});

test('a new user must set up two-step sign-in, sees a QR code and must confirm saving recovery codes', async ({ page }) => {
  await signIn(page, 'tf-setup@example.test');
  await expect(page).toHaveURL(/\/two-factor\/setup$/);
  await page.getByRole('button', { name: 'Start set-up' }).click();
  await expect(page.getByAltText(/QR code/)).toBeVisible();
  await expect(page.getByTestId('shared-key')).toContainText('ABCD EFGH');

  await page.getByLabel('6-digit code').fill('654321');
  await page.getByRole('button', { name: 'Turn on' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('not correct');

  await page.getByLabel('6-digit code').fill('123456');
  await page.getByRole('button', { name: 'Turn on' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Save your recovery codes' })).toBeVisible();
  await expect(page.getByTestId('recovery-codes').locator('li')).toHaveCount(10);
  const next = page.getByRole('button', { name: 'Continue to my account' });
  await expect(next).toBeDisabled();
  await page.getByLabel('I have saved my recovery codes.').check();
  await next.click();
  await expect(page).toHaveURL(/\/account$/);
});

test('without the pending step the verify page sends the visitor back to sign in', async ({ page }) => {
  await page.goto('/two-factor');
  await expect(page).toHaveURL(/\/login$/);
});

test('the account page shows two-step status and creates new recovery codes only with the password', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'tf-account');
  const page = await context.newPage();
  await page.goto('/account');
  await expect(page.getByText('Recovery codes left: 7')).toBeVisible();
  await page.getByRole('button', { name: 'Create new recovery codes' }).click();
  await page.getByLabel('Your password').fill('wrong-password-here');
  await page.getByRole('button', { name: 'Create codes' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('not correct');
  await page.getByLabel('Your password').fill('right-password');
  await page.getByRole('button', { name: 'Create codes' }).click();
  await expect(page.getByText('Your new recovery codes')).toBeVisible();
  await context.close();
});

test('the two-step pages have no WCAG A/AA violations', async ({ page }) => {
  const check = async () =>
    (await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze()).violations.map((v) => `${v.id}: ${v.help}`);

  await signIn(page, 'tf-verify@example.test');
  await expect(page.getByRole('heading', { level: 1, name: 'Two-step verification' })).toBeVisible();
  expect(await check()).toEqual([]);

  await page.context().clearCookies();
  await signIn(page, 'tf-setup@example.test');
  await page.getByRole('button', { name: 'Start set-up' }).click();
  await expect(page.getByAltText(/QR code/)).toBeVisible();
  expect(await check()).toEqual([]);

  await page.getByLabel('6-digit code').fill('123456');
  await page.getByRole('button', { name: 'Turn on' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Save your recovery codes' })).toBeVisible();
  expect(await check()).toEqual([]);
});
