import { defineConfig, devices } from '@playwright/test';

// The end-to-end and accessibility tests run against the demo build: the same static files
// GitHub Pages serves, with the API answered in the browser. No API or database needed.
// Build first: npm run build:demo
const port = 4310;
const base = '/fespiritu-portfolio/casetrack/';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env['CI'],
  retries: process.env['CI'] ? 1 : 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'e2e-report' }]],
  use: {
    baseURL: `http://localhost:${port}${base}`,
    trace: 'retain-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: `node scripts/serve-static.mjs dist/client/browser ${port} ${base}`,
    url: `http://localhost:${port}${base}`,
    reuseExistingServer: !process.env['CI'],
  },
});
