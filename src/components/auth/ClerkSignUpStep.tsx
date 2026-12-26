"use client";

import { SignUp } from "@clerk/nextjs";
import { clerkFormTheme } from "./ClerkTheme";

/**
 * Clerk's sign up, placed where the old password field was. Once the person
 * has signed up (and confirmed their email, if Clerk asks), Clerk brings them
 * back to `returnTo` to fill in their profile. Someone who already has an
 * account and presses Google here is signed in instead, which Clerk redirects
 * separately, so both go to `returnTo`; it sends people with a profile on.
 */
export function ClerkSignUpStep({ returnTo }: { returnTo: string }) {
  return (
    <SignUp
      routing="hash"
      forceRedirectUrl={returnTo}
      signInForceRedirectUrl={returnTo}
      signInUrl={`/signin?next=${encodeURIComponent(returnTo)}`}
      appearance={clerkFormTheme}
    />
  );
}
