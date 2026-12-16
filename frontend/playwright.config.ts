import { defineConfig, devices } from "@playwright/test";

/** End-to-end tests run against the demo data mode, so no backend or database is needed. */
export default defineConfig({
  testDir: "e2e",
  fullyParallel: true,
  reporter: [["list"]],
  use: { baseURL: "http://127.0.0.1:5179", trace: "retain-on-failure" },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] }, testIgnore: /mobile\.spec\.ts/ },
    { name: "mobile", use: { ...devices["Pixel 7"] }, testMatch: /mobile\.spec\.ts/ },
  ],
  webServer: {
    command: "npx vite --port 5179 --strictPort --host 127.0.0.1",
    url: "http://127.0.0.1:5179",
    reuseExistingServer: false,
    env: { VITE_DATA_MODE: "demo" },
  },
});
