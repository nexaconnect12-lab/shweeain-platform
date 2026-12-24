import { defineConfig, devices } from '@playwright/test';

// End-to-end tests against a production build (`npm run build` first), a mock OpenID Connect provider
// (tests/mock-oidc) and the synthetic fake admin API (tests/fake-api). Serial: the mocks keep state across steps.
export const PORTAL = 'http://localhost:3201';
export const OIDC = 'http://127.0.0.1:5198';
export const API = 'http://127.0.0.1:5197';
const SECRET = 'e2e-synthetic-secret';

export default defineConfig({
  testDir: 'tests/e2e',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
  use: { baseURL: PORTAL, trace: 'retain-on-failure' },
  projects: [{ name: 'desktop', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    { command: 'node tests/fake-api/server.mjs', url: `${API}/__requests`, reuseExistingServer: false, env: { FAKE_API_PORT: '5197' } },
    {
      command: 'node tests/mock-oidc/server.mjs',
      url: `${OIDC}/__stats`,
      reuseExistingServer: false,
      env: { MOCK_OIDC_PORT: '5198', MOCK_OIDC_CLIENT_SECRET: SECRET, MOCK_OIDC_PORTAL_URL: PORTAL },
    },
    {
      command: 'node node_modules/next/dist/bin/next start --port 3201',
      url: `${PORTAL}/signed-out`,
      reuseExistingServer: false,
      env: {
        ADMIN_OIDC_ISSUER: `${OIDC}/realms/shweeain`,
        ADMIN_OIDC_CLIENT_ID: 'shweeain-admin',
        ADMIN_OIDC_CLIENT_SECRET: SECRET,
        ADMIN_PUBLIC_URL: PORTAL,
        ADMIN_API_BASE_URL: API,
        ADMIN_SESSION_IDLE_MINUTES: '30',
        ADMIN_SESSION_MAX_HOURS: '8',
        // One trusted proxy hop so tests can act as different client addresses (X-Forwarded-For); browser requests
        // carry none, so Next.js sets the socket address and they share one limit.
        ADMIN_TRUSTED_PROXY_HOPS: '1',
        ADMIN_AUTH_RATE_LIMIT_PER_MINUTE: '150',
      },
    },
  ],
});
