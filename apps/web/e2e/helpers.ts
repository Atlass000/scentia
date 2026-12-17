import type { Browser, Page } from '@playwright/test';

// The mock API treats the cookie `mock-session=<name>` as "signed in as <name>" (see mock-api.mjs).
export async function signedInContext(browser: Browser, baseURL: string, user: string) {
  const context = await browser.newContext();
  await context.addCookies([{ name: 'mock-session', value: user, url: baseURL }]);
  return context;
}

// Stands in for Cloudflare's Turnstile script (tests never reach the real network): "solves" the check at once,
// or never when `silent` is set.
export async function fakeTurnstile(page: Page, silent = false) {
  await page.route('https://challenges.cloudflare.com/turnstile/v0/api.js*', (route) =>
    route.fulfill({
      contentType: 'text/javascript',
      body: `window.turnstile = { render: (el, o) => { ${silent ? '' : "o.callback('e2e-token');"} return 'w1'; }, remove: () => {} };`,
    }),
  );
}
