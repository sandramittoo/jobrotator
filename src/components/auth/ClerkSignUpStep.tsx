"use client";

import { SignUp } from "@clerk/nextjs";
import { clerkFormTheme } from "./ClerkTheme";

/**
 * Clerk's sign up, placed where the old password field was. Once the person
 * has signed up (and confirmed their email, if Clerk asks), Clerk brings them
 * back to `returnTo` to fill in their profile.
 */
export function ClerkSignUpStep({ returnTo }: { returnTo: string }) {
  return (
    <SignUp
      routing="hash"
      forceRedirectUrl={returnTo}
      signInUrl={`/signin?next=${encodeURIComponent(returnTo)}`}
      appearance={clerkFormTheme}
    />
  );
}
