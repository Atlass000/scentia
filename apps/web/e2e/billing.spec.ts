import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

test('the pricing page lists the three plans without inventing prices', async ({ page }) => {
  await page.goto('/pricing');
  await expect(page.getByRole('heading', { level: 1, name: 'Plans' })).toBeVisible();
  for (const name of ['Free', 'Essential', 'Premium']) {
    await expect(page.getByRole('heading', { level: 2, name })).toBeVisible();
  }
  await expect(page.locator('main')).not.toContainText(/[$€₺]\s?\d/);
});

test('a signed-out visitor who picks a plan is sent to sign in', async ({ page }) => {
  await page.goto('/pricing');
  await page.getByLabel(/accept the/).check();
  await page.getByRole('button', { name: 'Choose Essential, monthly' }).click();
  await expect(page).toHaveURL(/\/login$/);
});

test('a signed-in free user picks a plan and is handed to the payment page', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'free-user');
  const page = await context.newPage();
  await page.goto('/pricing');
  const choose = page.getByRole('button', { name: 'Choose Premium, yearly' });
  await expect(choose).toBeDisabled();
  await expect(page.getByTestId('renewal-premium-year')).toContainText('Renews automatically every year until you cancel');
  await page.getByLabel(/accept the/).check();
  let sent: Record<string, unknown> | null = null;
  await page.route('**/api/v1/billing/checkout', async (route) => {
    sent = route.request().postDataJSON();
    await route.continue();
  });
  await choose.click();
  await expect(page).toHaveURL(/localhost:8080\/fake-checkout/);
  expect(sent).toMatchObject({ plan: 'premium', interval: 'year', acceptedRenewalTerms: true });
  await context.close();
});

test('the account page shows the plan: upgrade for Free, manage billing for a paying user', async ({ browser, baseURL }) => {
  const free = await signedInContext(browser, baseURL!, 'free-two');
  const freePage = await free.newPage();
  await freePage.goto('/account');
  await expect(freePage.getByRole('heading', { level: 2, name: 'Subscription' })).toBeVisible();
  await expect(freePage.getByRole('link', { name: 'See plans' })).toBeVisible();
  await expect(freePage.getByRole('button', { name: 'Manage billing' })).toHaveCount(0);
  await free.close();

  const paid = await signedInContext(browser, baseURL!, 'paid-user');
  const paidPage = await paid.newPage();
  await paidPage.goto('/account?checkout=success');
  await expect(paidPage.getByText('Your plan is being activated', { exact: false })).toBeVisible();
  await expect(paidPage.locator('#plan-h + div')).toContainText('Premium');
  await paidPage.getByRole('button', { name: 'Manage billing' }).click();
  await expect(paidPage).toHaveURL(/localhost:8080\/fake-portal/);
  await paid.close();
});
