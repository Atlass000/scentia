import { defineConfig } from '@playwright/test';

// Runs against a production build (`npm run build` first). PW_CHROMIUM can point to a local Chromium binary.
export default defineConfig({
  testDir: './e2e',
  reporter: 'list',
  use: {
    baseURL: 'http://localhost:3100',
    launchOptions: process.env.PW_CHROMIUM ? { executablePath: process.env.PW_CHROMIUM } : {},
  },
  webServer: [
    {
      // Stands in for the API on the port the web app proxies to by default.
      command: 'node e2e/mock-api.mjs',
      url: 'http://127.0.0.1:8080/health',
      reuseExistingServer: !process.env.CI,
      timeout: 30_000,
    },
    {
      command: 'npx next start -p 3100',
      // A site key switches the sign-up bot check on; the tests stand in for Cloudflare's script.
      env: { TURNSTILE_SITE_KEY: 'e2e-site-key' },
      url: 'http://localhost:3100/health',
      reuseExistingServer: !process.env.CI,
      timeout: 60_000,
    },
  ],
});
