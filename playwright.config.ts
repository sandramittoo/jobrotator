import { defineConfig } from "@playwright/test";

// A port of its own, so the suite never collides with a dev server on 3000.
const PORT = 3217;

// The headless shell already on this machine, so no browser download is needed.
const CHROME =
  process.env.PLAYWRIGHT_CHROME ??
  "/Users/kimanimcleish/Library/Caches/ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-mac-arm64/chrome-headless-shell";

/**
 * End-to-end checks against `next dev`. By default the site runs with the
 * Clerk keys in .env.local. Set E2E_DEMO=1 to run it in demo mode instead,
 * where the in-browser demo store handles sign in.
 */
export default defineConfig({
  testDir: "e2e",
  // Clerk mode: fetch a Clerk testing token before the suite (skipped in demo mode).
  globalSetup: "./e2e/global.setup.ts",
  timeout: 60_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  reporter: "list",
  use: {
    baseURL: `http://localhost:${PORT}`,
    launchOptions: { executablePath: CHROME },
  },
  webServer: {
    command: `npx next dev --port ${PORT}`,
    url: `http://localhost:${PORT}`,
    timeout: 180_000,
    // Never reuse a server: it may be running in the other mode.
    reuseExistingServer: false,
    env: process.env.E2E_DEMO === "1" ? { NEXT_PUBLIC_DEMO: "1" } : {},
  },
});
