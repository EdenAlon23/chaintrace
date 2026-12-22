import { defineConfig, devices } from '@playwright/test'

/**
 * End-to-end tests against the production build, served with the real nginx security headers
 * (CSP included) and talking to a real API. Start the API first, then `npm run test:e2e`:
 *   CHAINTRACE_API      API origin (default http://127.0.0.1:5099)
 *   E2E_EMAIL/PASSWORD  an account on that API (e.g. the bootstrap admin)
 * Every page load refreshes the session, so run that API with a looser sign-in limit
 * (RateLimiting__AuthPermitsPerMinute=200); the default of 10 a minute is meant for people.
 * Not run in CI yet: it needs a running API and database. See README, "Web client".
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  reporter: 'list',
  use: {
    baseURL: 'http://127.0.0.1:4173',
    trace: 'off',
    ...devices['Desktop Chrome'],
    launchOptions: process.env['PLAYWRIGHT_CHROMIUM_PATH'] ? { executablePath: process.env['PLAYWRIGHT_CHROMIUM_PATH'] } : {},
  },
  webServer: {
    command: 'node e2e/serve.mjs',
    url: 'http://127.0.0.1:4173',
    reuseExistingServer: false,
  },
})
