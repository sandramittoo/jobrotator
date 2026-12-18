import { clerkSetup } from "@clerk/testing/playwright";

/**
 * Clerk mode only: fetches a testing token so the suite can sign in without
 * bot protection getting in the way. It reads the dev instance keys from
 * .env.local and sets CLERK_FAPI and CLERK_TESTING_TOKEN for the workers.
 * Demo mode has no Clerk, so there is nothing to set up.
 */
export default async function globalSetup() {
  if (process.env.E2E_DEMO === "1") return;
  await clerkSetup();
}
