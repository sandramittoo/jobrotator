import { defineConfig } from "@playwright/test";

/**
 * Plain unit tests on Playwright's test runner: no browser, no web server.
 * Vitest arrives with Task 22's API client; these can move there then.
 */
export default defineConfig({
  testDir: "tests/unit",
  reporter: "list",
});
