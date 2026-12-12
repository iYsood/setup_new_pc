import { defineConfig, devices } from '@playwright/test';

const port = 8766;

export default defineConfig({
  testDir: './specs',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: `http://127.0.0.1:${port}/`,
    // The app window opens at 1280×800 and can shrink to its minimum size.
    viewport: { width: 1280, height: 800 },
    trace: 'retain-on-failure',
  },
  // WebView2 is Chromium (Windows), and WebKitGTK is WebKit (Linux).
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1280, height: 800 } } },
    { name: 'webkit', use: { ...devices['Desktop Safari'], viewport: { width: 1280, height: 800 } } },
  ],
  // Rebuilds the TypeScript UI first, so the tests always run what ui-src says.
  webServer: { command: 'npm --prefix ../../src/D7M.Services/ui-src run build && node serve.mjs', url: `http://127.0.0.1:${port}/`, reuseExistingServer: !process.env.CI, env: { PORT: String(port) } },
});
