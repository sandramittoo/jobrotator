/**
 * The platform the screens use: the API when Clerk is on, the in-browser
 * demo store otherwise (authMode.ts holds the one rule for that). Both are
 * exported; `remoteEnabled` says which one is live.
 */
import { clerkEnabled } from "@/lib/authMode";
import * as remote from "./remote";
import * as demo from "./store";

export const remoteEnabled = clerkEnabled;

/** The live implementation. Callers narrow on `remoteEnabled`. */
export const platformImpl: typeof remote | typeof demo = clerkEnabled ? remote : demo;

export { demo, remote };
