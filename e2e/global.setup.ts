import { clerkSetup } from "@clerk/testing/playwright";
import { loadEnvConfig } from "@next/env";

// The suite signs up made-up people, so it must never reach the real database.
const TEST_APIS = ["localhost", "127.0.0.1", "api-staging-4c1ebf35.up.railway.app"];

function refuseProduction() {
  loadEnvConfig(process.cwd());
  const keys = [process.env.CLERK_SECRET_KEY, process.env.NEXT_PUBLIC_CLERK_PUBLISHABLE_KEY];
  if (keys.some((key) => /^(sk|pk)_live_/.test(key ?? "")))
    throw new Error("The e2e suite creates test people: use the Clerk development keys, never the live ones.");
  const api = process.env.NEXT_PUBLIC_API_URL;
  if (api && !TEST_APIS.includes(new URL(api).hostname))
    throw new Error(`The e2e suite only runs against staging or localhost, not ${api}.`);
}

/**
 * Clerk mode only: fetches a testing token so the suite can sign in without
 * bot protection getting in the way. It reads the dev instance keys from
 * .env.local and sets CLERK_FAPI and CLERK_TESTING_TOKEN for the workers.
 * Demo mode has no Clerk, so there is nothing to set up.
 */
export default async function globalSetup() {
  if (process.env.E2E_DEMO === "1") return;
  refuseProduction();
  await clerkSetup();
}
