import { expect, test } from '@playwright/test';
import { fakeTurnstile } from './helpers';

test('sign-up asks for date of birth, 18+ and terms, and marketing is an unticked optional choice', async ({ page }) => {
  await fakeTurnstile(page);
  await page.goto('/register');
  const marketing = page.getByLabel(/news and launch e-mails/);
  await expect(marketing).not.toBeChecked();
  await expect(page.getByLabel(/18 years old or older/)).toHaveAttribute('required', '');
  await expect(page.getByLabel(/I accept the/)).toHaveAttribute('required', '');
  await expect(marketing).not.toHaveAttribute('required', '');

  let body: Record<string, unknown> | null = null;
  await page.route('**/api/v1/auth/register', async (route) => {
    body = route.request().postDataJSON();
    await route.fulfill({ status: 202, contentType: 'application/json', body: '{"message":"ok"}' });
  });
  await page.getByLabel('Name', { exact: true }).fill('Ada');
  await page.getByLabel('E-mail', { exact: true }).fill('ada@example.test');
  await page.getByLabel('Date of birth').fill('1990-05-01');
  await page.getByLabel(/18 years old or older/).check();
  await page.getByLabel(/I accept the/).check();
  await page.getByRole('button', { name: 'Create account' }).click();
  await expect(page.getByText('Check your inbox', { exact: false })).toBeVisible();
  expect(body).toMatchObject({ dateOfBirth: '1990-05-01', ageConfirmed: true, termsAccepted: true, marketingOptIn: false, humanToken: 'e2e-token' });
});

test('the sign-up button stays disabled until the bot check passes', async ({ page }) => {
  await fakeTurnstile(page, true);
  await page.goto('/register');
  await expect(page.getByTestId('human-check')).toBeAttached();
  await expect(page.getByRole('button', { name: 'Create account' })).toBeDisabled();
});

test('only the sign-up page may talk to Cloudflare (CSP)', async ({ request }) => {
  const register = (await request.get('/register')).headers()['content-security-policy'] ?? '';
  expect(register).toContain('frame-src https://challenges.cloudflare.com');
  expect(register).toContain("connect-src 'self' https://challenges.cloudflare.com");
  for (const path of ['/', '/login', '/privacy']) {
    const csp = (await request.get(path)).headers()['content-security-policy'] ?? '';
    expect(csp, path).not.toContain('cloudflare');
  }
});

test('the unsubscribe page works from a mail link without signing in', async ({ page }) => {
  await page.goto('/unsubscribe?token=bad');
  await page.getByRole('button', { name: 'Unsubscribe' }).click();
  await expect(page.getByRole('alert').filter({ hasText: 'not valid' })).toBeVisible();

  await page.goto('/unsubscribe?token=good-token');
  await page.getByRole('button', { name: 'Unsubscribe' }).click();
  await expect(page.getByText('You are unsubscribed.', { exact: false })).toBeVisible();
});
