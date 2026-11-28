import { existsSync } from "node:fs";
import { defineConfig, devices } from "@playwright/test";

// Same local-only values `make up` uses (synthetic test Users only).
if (existsSync("../.env.local")) process.loadEnvFile("../.env.local");

export default defineConfig({
  testDir: "./e2e",
  globalSetup: "./e2e/global-setup.ts",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: "http://localhost:5173",
    // The product's default language; tests that check other languages set their own locale.
    locale: "pt-BR",
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
});
