import { defineConfig, devices } from "@playwright/test";

const baseURL = process.env.E2E_BASE_URL ?? "http://localhost:3000";

/**
 * Full-stack checks in a real browser. They need a running API and site, and create their own shops, so point them at
 * a local or throwaway API only. The browser is the one already on the machine; CI has Chrome.
 */
export default defineConfig({
  testDir: "e2e",
  fullyParallel: true,
  workers: 2,
  retries: process.env.CI ? 1 : 0,
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  expect: { timeout: 10_000 },
  use: {
    baseURL,
    channel: process.env.E2E_BROWSER ?? "chrome",
    timezoneId: "Africa/Cairo",
    trace: "retain-on-failure",
  },
  projects: [
    { name: "phone", use: { ...devices["Pixel 7"] } },
    {
      name: "desktop",
      use: { viewport: { width: 1440, height: 900 } },
      testIgnore: /booking\.spec/,
    },
  ],
});
