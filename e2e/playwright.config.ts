import { defineConfig, devices } from '@playwright/test';
import path from 'node:path';

const port = 5080;
const ci = !!process.env.CI;
// Set to test an app that is already running somewhere, e.g. the Azure deployment:
// E2E_BASE_URL=https://ca-helpdesk.<env>.polandcentral.azurecontainerapps.io npx playwright test
const deployedUrl = process.env.E2E_BASE_URL;

/**
 * Runs the real app: the ASP.NET Core API serving the built Angular files, on a real PostgreSQL database.
 * Build the client first (`npm run build` in ../client), then `npm test` here.
 * With E2E_BASE_URL set, the same tests run against that deployed app instead, and nothing is started locally.
 */
export default defineConfig({
  testDir: './tests',
  fullyParallel: false,
  workers: 1,
  forbidOnly: ci,
  retries: ci ? 1 : 0,
  reporter: ci ? [['github'], ['html', { open: 'never' }]] : 'list',
  timeout: 30_000,
  expect: { timeout: 7_000 },
  use: {
    baseURL: deployedUrl ?? `http://localhost:${port}`,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        // Lets a machine with its own Chromium skip `playwright install`.
        launchOptions: process.env.PW_CHROMIUM_PATH ? { executablePath: process.env.PW_CHROMIUM_PATH } : {},
      },
    },
  ],
  webServer: deployedUrl ? undefined : {
    command: `dotnet run --project ../server/Helpdesk.Api --urls http://localhost:${port}`,
    url: `http://localhost:${port}/api/health`,
    reuseExistingServer: !ci,
    timeout: 180_000,
    env: {
      DATABASE_URL: process.env.E2E_DATABASE_URL ?? 'Host=localhost;Port=5435;Database=helpdesk_e2e;Username=postgres;Password=postgres',
      ASPNETCORE_WEBROOT: path.resolve(__dirname, '../client/dist/client/browser'),
      // The tests sign in many times in a row.
      RateLimit__AuthPerMinute: '1000',
    },
  },
});
