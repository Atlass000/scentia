import { defineConfig } from '@playwright/test';

// Runs against a production build (`npm run build` first). PW_CHROMIUM can point to a local Chromium binary.
export default defineConfig({
  testDir: './e2e',
  reporter: 'list',
  use: {
    baseURL: 'http://localhost:3100',
    launchOptions: process.env.PW_CHROMIUM ? { executablePath: process.env.PW_CHROMIUM } : {},
  },
  webServer: {
    command: 'npx next start -p 3100',
    url: 'http://localhost:3100/health',
    reuseExistingServer: !process.env.CI,
    timeout: 60_000,
  },
});
