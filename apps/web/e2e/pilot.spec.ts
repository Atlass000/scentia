import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { fakeTurnstile, signedInContext as signedIn } from './helpers';

// F9: closed pilot. The API is a mock; /api/v1/__test/pilot flips the pilot setting there.

const mock = 'http://127.0.0.1:8080';

test.describe.configure({ mode: 'serial' });

test.afterEach(async ({ request }) => {
  await request.get(`${mock}/api/v1/__test/pilot?on=0`);
});

test('during the pilot sign-up asks for an invitation code and the footer says so', async ({ page, request }) => {
  await request.get(`${mock}/api/v1/__test/pilot?on=1`);
  await fakeTurnstile(page);
  await page.goto('/register');
  await expect(page.getByLabel('Invitation code')).toBeVisible();
  await page.goto('/privacy');
  await expect(page.getByTestId('pilot-note')).toContainText('closed pilot');
  await expect(page.getByTestId('pilot-feedback')).toHaveAttribute('href', /^mailto:feedback@example\.com\?subject=/);
  const scan = await new AxeBuilder({ page }).analyze();
  expect(scan.violations).toEqual([]);
});

test('without the pilot setting there is no code field and no note', async ({ page }) => {
  await fakeTurnstile(page);
  await page.goto('/register');
  await expect(page.getByLabel('Invitation code')).toHaveCount(0);
  await page.goto('/privacy');
  await expect(page.getByTestId('pilot-note')).toHaveCount(0);
});

test('an admin makes invitation codes and sees them once', async ({ browser, baseURL }) => {
  const admin = await signedIn(browser, baseURL!, 'admin-1');
  await admin.addCookies([{ name: 'scentia-consent', value: 'all', url: baseURL! }]);
  const page = await admin.newPage();
  await page.goto('/admin/invitations');
  await expect(page.getByRole('heading', { level: 1, name: 'Pilot invitations' })).toBeVisible();
  await page.getByLabel('How many codes (1 to 50)').fill('3');
  await page.getByRole('button', { name: 'Create codes' }).click();
  await expect(page.getByTestId('new-codes').getByRole('listitem')).toHaveCount(3);
  await expect(page.getByTestId('invites-list')).toContainText('open until');
  await page.getByLabel('How many codes (1 to 50)').fill('500');
  await page.getByRole('button', { name: 'Create codes' }).click();
  await expect(page.locator('main [role=alert]')).toBeVisible();
  const scan = await new AxeBuilder({ page }).analyze();
  expect(scan.violations).toEqual([]);
});
