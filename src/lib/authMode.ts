/**
 * Which sign-in the site uses, decided once at build time.
 *
 * Clerk runs only when a publishable key is set and demo mode is off. In
 * every other case (NEXT_PUBLIC_DEMO=1, or no key, as on the live site until
 * the cut-over) the site behaves exactly as before: no ClerkProvider, the
 * proxy lets every request through, and the in-browser demo store handles
 * sign in, sign up and joining.
 *
 * The env vars are read with literal names so Next can inline them.
 */
export const demoFlag = process.env.NEXT_PUBLIC_DEMO === "1";

export const clerkPublishableKey = process.env.NEXT_PUBLIC_CLERK_PUBLISHABLE_KEY ?? "";

export const clerkEnabled = !demoFlag && clerkPublishableKey.length > 0;
