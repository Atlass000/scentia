import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';
import { signedInContext } from './helpers';

test('a signed-out visitor is sent to sign in and an ordinary user is simply refused', async ({ page, browser, baseURL }) => {
  await page.goto('/admin');
  await expect(page).toHaveURL(/\/login$/);

  const context = await signedInContext(browser, baseURL!, 'ordinary');
  const user = await context.newPage();
  await user.goto('/admin');
  await expect(user.locator('main [role=alert]')).toContainText('You do not have access to this page.');
  await expect(user.getByRole('link', { name: 'Users', exact: true })).toHaveCount(0);
  await expect(user.locator('meta[name="robots"]')).toHaveAttribute('content', /noindex/);
  await context.close();
});

test('an admin sees the dashboard with system health', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'admin-one');
  const page = await context.newPage();
  await page.goto('/admin');
  await expect(page.getByRole('heading', { level: 1, name: 'Dashboard' })).toBeVisible();
  await expect(page.getByText('All modules are reachable and fully migrated.')).toBeVisible();
  await expect(page.getByText('Users: 12 (10 confirmed, 1 locked).')).toBeVisible();
  await context.close();
});

test('an admin hides and edits a fragrance, and invalid edits show the reasons', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'admin-two');
  const page = await context.newPage();
  await page.goto('/admin/catalog');
  await page.getByRole('link', { name: /Edit Oud Wood/ }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Oud Wood' })).toBeVisible();

  await page.getByRole('button', { name: 'Hide from visitors' }).click();
  await expect(page.getByRole('button', { name: 'Publish again' })).toBeVisible();
  await page.getByRole('button', { name: 'Publish again' }).click();
  await expect(page.getByRole('button', { name: 'Hide from visitors' })).toBeVisible();

  await page.getByLabel('Name').fill('   ');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.locator('main [role=alert]')).toContainText('name is required.');
  await page.getByLabel('Name').fill('Oud Wood Reserve');
  await page.getByRole('button', { name: 'Save changes' }).click();
  await expect(page.getByText('Saved.')).toBeVisible();
  await context.close();
});

test('locking a user needs the admin password', async ({ browser, baseURL }) => {
  const context = await signedInContext(browser, baseURL!, 'admin-three');
  const page = await context.newPage();
  await page.goto('/admin/users');
  await page.getByRole('link', { name: 'someone@example.test' }).click();
  const lock = page.getByRole('button', { name: 'Lock account' });
  await expect(lock).toBeDisabled();

  await page.getByLabel('Your password').fill('nope');
  await lock.click();
  await expect(page.locator('main [role=alert]')).toContainText('The password is not correct.');

  await page.getByLabel('Your password').fill('right-password');
  await lock.click();
  await expect(page.getByRole('button', { name: 'Unlock account' })).toBeVisible();
  await context.close();
});

for (const path of ['/admin', '/admin/catalog', '/admin/catalog?id=tom-ford--oud-wood', '/admin/users', '/admin/users?id=u-1', '/admin/audit']) {
  test(`no WCAG A/AA violations on ${path}`, async ({ browser, baseURL }) => {
    const context = await signedInContext(browser, baseURL!, 'admin-axe');
    const page = await context.newPage();
    await page.goto(path);
    await expect(page.locator('main h1')).toBeVisible();
    const results = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']).analyze();
    expect(results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.length})`)).toEqual([]);
    await context.close();
  });
}
