import type { Browser } from '@playwright/test';

// The mock API treats the cookie `mock-session=<name>` as "signed in as <name>" (see mock-api.mjs).
export async function signedInContext(browser: Browser, baseURL: string, user: string) {
  const context = await browser.newContext();
  await context.addCookies([{ name: 'mock-session', value: user, url: baseURL }]);
  return context;
}
