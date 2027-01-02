import { defineConfig, devices } from '@playwright/test';

// End-to-end tests against a production build (`npm run build` first) and the synthetic fake API.
// Port 3100: the site as it is today (not indexable). Port 3101: the same build configured as an indexable
// production site, to check robots.txt, sitemaps and robots metadata (fetched, not rendered: it sends HSTS).
const API = 'http://127.0.0.1:5199';
const next = 'node node_modules/next/dist/bin/next start';

export default defineConfig({
  testDir: 'tests/e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
  use: { baseURL: 'http://localhost:3100', trace: 'retain-on-failure' },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'] } },
    { name: 'mobile', use: { ...devices['Pixel 7'] }, testMatch: /layout\.spec\.ts/ },
  ],
  webServer: [
    { command: 'node tests/fake-api/server.mjs', url: `${API}/__stats`, reuseExistingServer: false, env: { FAKE_API_PORT: '5199' } },
    {
      command: `${next} --port 3100`,
      url: 'http://localhost:3100/robots.txt',
      reuseExistingServer: false,
      env: { SHWEEAIN_API_URL: API, SHWEEAIN_SITE_URL: 'http://localhost:3100', SHWEEAIN_CACHE_SECONDS: '0' },
    },
    {
      command: `${next} --port 3101`,
      url: 'http://localhost:3101/robots.txt',
      reuseExistingServer: false,
      // One trusted proxy, as on the server: tests name the visitor in X-Forwarded-For.
      // Caching on (2 s), as in production, to check that removed listings do not outlive the cache.
      env: { SHWEEAIN_API_URL: API, SHWEEAIN_SITE_URL: 'https://shweeain.example', SHWEEAIN_SITE_INDEXING: 'allow', SHWEEAIN_PRIVACY_CONTACT: 'privacy@shweeain.example', SHWEEAIN_OPERATOR_NAME: 'Synthetic Operator', SHWEEAIN_CACHE_SECONDS: '2', SHWEEAIN_TRUSTED_PROXY_HOPS: '1', SHWEEAIN_PAGES_PER_MINUTE: '200', SHWEEAIN_BACKGROUND_PER_MINUTE: '300' },
    },
  ],
});
