import { expect, test } from '@playwright/test';

test('the cookie banner appears first, remembers the choice and can be reopened from the footer', async ({ page, context }) => {
  await page.goto('/');
  const banner = page.getByRole('region', { name: 'Cookies' });
  await expect(banner).toBeVisible();
  await banner.getByRole('button', { name: 'Essential only' }).click();
  await expect(banner).toBeHidden();
  const cookie = (await context.cookies()).find((c) => c.name === 'scentia-consent');
  expect(cookie?.value).toBe('essential');
  expect(cookie?.sameSite).toBe('Lax');

  await page.reload();
  await expect(banner).toBeHidden();
  await page.getByRole('button', { name: 'Cookie settings' }).click();
  await expect(banner).toBeVisible();
  await banner.getByRole('button', { name: 'Accept all' }).click();
  expect((await context.cookies()).find((c) => c.name === 'scentia-consent')?.value).toBe('all');
});

test('no optional cookie is set before the visitor chooses', async ({ page, context }) => {
  await page.goto('/finder');
  const names = (await context.cookies()).map((c) => c.name).filter((n) => n !== 'scentia-locale');
  expect(names).toEqual([]);
});
