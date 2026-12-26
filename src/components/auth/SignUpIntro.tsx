"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { useSignOut } from "@/components/platform/PlatformShell";
import { clerkEnabled } from "@/lib/authMode";
import { AccountError } from "./AccountError";
import { AuthHeading } from "./AuthLayout";
import { ROLE_HOME, useAccount } from "./useAccount";

/**
 * The words around the two choices on /signup. Someone who is already signed
 * in (with Google, say) has an account and only needs a profile, so they are
 * told that instead of being asked to create an account again. Someone with a
 * profile has nothing to do here and goes to their dashboard.
 */
export function SignUpIntro({ children }: { children: ReactNode }) {
  const me = useAccount();
  const router = useRouter();
  const signOut = useSignOut("/signin");
  // The demo keeps its old behaviour: a sample account can still look at this page.
  const settled = clerkEnabled && me.signedIn && me.ready;
  const home = settled && me.role ? ROLE_HOME[me.role] : null;
  useEffect(() => {
    if (home) router.replace(home);
  }, [home, router]);

  if (clerkEnabled && me.signedIn && (!me.ready || home))
    return <div role="status" aria-label="Loading" className="h-[30rem] skeleton rounded-[1rem]" />;

  if (settled && me.error) return <AccountError message={me.error} onRetry={me.retry} />;

  if (settled)
    return (
      <>
        <AuthHeading eyebrow="You are signed in. One more step." title="Set up your profile">
          Choose how you will use Job Rotator. It takes a few minutes.
        </AuthHeading>
        {children}
        <p className="mt-8 text-center text-ink-soft">
          Signed in as <span className="font-medium break-words text-fg">{me.email || me.name}</span>.{" "}
          <button type="button" onClick={signOut} className="font-medium text-ink underline underline-offset-4">
            Use a different account
          </button>
        </p>
      </>
    );

  return (
    <>
      <AuthHeading eyebrow="Get started" title="Create an account">
        Choose how you will use Job Rotator. It takes a few minutes.
      </AuthHeading>
      {children}
      <p className="mt-8 text-center text-ink-soft">
        Already have an account?{" "}
        <Link href="/signin" className="font-medium text-ink underline underline-offset-4">
          Sign in
        </Link>
      </p>
    </>
  );
}
