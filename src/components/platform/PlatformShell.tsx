"use client";

import { FlaskConical, LogIn, RotateCcw } from "lucide-react";
import { useEffect, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { Skeleton } from "@/components/ui/Skeleton";
import { Container } from "@/components/ui/SectionHeading";
import { platform, usePlatform } from "@/lib/platform/store";
import type { PlatformState, Role } from "@/lib/platform/types";

const ROLE_COPY: Record<Role, { title: string; body: string; signup?: { href: string; label: string } }> = {
  member: {
    title: "Sign in to your profile",
    body: "See your place in line, answer offers and keep your skills and certificates up to date.",
    signup: { href: "/join", label: "Create your profile" },
  },
  employer: {
    title: "Sign in to hire",
    body: "Post openings, request cover and watch the rotation fill your roles.",
    signup: { href: "/register", label: "Register your company" },
  },
  admin: {
    title: "Admin sign in",
    body: "Run the platform: every opening, member and employer in one place.",
  },
};

const ROLE_PATH: Record<Role, string> = { member: "/account", employer: "/hire", admin: "/admin" };

/** Keeps offers moving while a dashboard is open: expired offers pass to the next person. */
export function useRotationClock() {
  useEffect(() => {
    platform.tick();
    const id = window.setInterval(() => platform.tick(), 60_000);
    return () => window.clearInterval(id);
  }, []);
}

/**
 * Wraps a signed-in area. Shows a skeleton until the browser store is read,
 * a sign-in card if the visitor is not signed in with the right role, and
 * the demo notice above everything.
 */
export function PlatformShell({
  role,
  children,
  signedOut,
}: {
  role: Role;
  children: (state: PlatformState) => ReactNode;
  /** Shown instead of the default sign-in card, such as a registration form. */
  signedOut?: ReactNode;
}) {
  const state = usePlatform();
  useRotationClock();

  return (
    <Container className="pt-6 pb-12 sm:pt-10">
      <DemoNotice />
      {!state ? (
        <DashboardSkeleton role={role} />
      ) : state.session?.role === role ? (
        <div className="content-in">{children(state)}</div>
      ) : (
        (signedOut ?? <SignInCard role={role} />)
      )}
    </Container>
  );
}

export function SignInCard({ role }: { role: Role }) {
  const copy = ROLE_COPY[role];
  return (
    <div className="mx-auto mt-10 max-w-lg animate-rise rounded-[1.125rem] border border-line bg-paper p-7 text-center sm:p-10">
      <span className="mx-auto grid size-14 place-items-center rounded-full bg-ink text-paper">
        <LogIn aria-hidden className="size-6" />
      </span>
      <h1 className="mt-6 font-display text-3xl font-bold tracking-[-0.04em]">{copy.title}</h1>
      <p className="mt-3 text-ink-soft">{copy.body}</p>
      <div className="mt-7 flex flex-col gap-2">
        <Button size="lg" href={`/signin?next=${ROLE_PATH[role]}`} className="w-full">
          Sign in
        </Button>
        {copy.signup && (
          <Button size="lg" variant="outline" href={copy.signup.href} className="w-full">
            {copy.signup.label}
          </Button>
        )}
      </div>
    </div>
  );
}

/** The whole page while it loads: used as a Suspense fallback. */
export function PlatformSkeleton({ role }: { role: Role }) {
  return (
    <Container className="pt-6 pb-12 sm:pt-10">
      <Skeleton className="h-5 w-80 max-w-full rounded-md" />
      <DashboardSkeleton role={role} />
    </Container>
  );
}

/** A placeholder shaped like the dashboard that is about to appear. */
export function DashboardSkeleton({ role }: { role: Role }) {
  return (
    <div role="status" aria-label="Loading" className="mt-8">
      <Skeleton className="h-5 w-32 rounded-full" />
      <Skeleton className="mt-3 h-12 w-2/3 max-w-md" />
      <div className="mt-6 flex gap-2">
        {[0, 1, 2, 3].map((i) => (
          <Skeleton key={i} className="h-10 w-28 rounded-xl" />
        ))}
      </div>
      {role === "member" && <Skeleton className="mt-6 h-20 w-full" />}
      <div className={role === "admin" ? "mt-6 grid gap-3 sm:grid-cols-3" : role === "employer" ? "mt-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-4" : "mt-6 grid gap-3 sm:grid-cols-3"}>
        {Array.from({ length: role === "employer" ? 4 : role === "admin" ? 6 : 3 }, (_, i) => (
          <Skeleton key={i} className="h-32" />
        ))}
      </div>
      <div className="mt-6 grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
        <div className="flex flex-col gap-3">
          {role === "member" ? (
            <>
              <Skeleton className="h-[26rem]" />
              <Skeleton className="h-40" />
            </>
          ) : (
            [0, 1, 2, 3].map((i) => <Skeleton key={i} className="h-28" />)
          )}
        </div>
        <div className="hidden flex-col gap-4 lg:flex">
          <Skeleton className={role === "member" ? "h-[30rem]" : "h-52"} />
          <Skeleton className="h-72" />
        </div>
      </div>
    </div>
  );
}

function DemoNotice() {
  return (
    <p className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-mute">
      <span className="inline-flex items-center gap-1.5 rounded-md bg-accent-soft px-2 py-0.5 font-medium text-accent-deep">
        <FlaskConical aria-hidden className="size-3.5" />
        Demo
      </span>
      Sample people and companies, saved in this browser only.
      <button
        type="button"
        onClick={() => {
          if (window.confirm("Reset the demo? Your changes in this browser will be cleared.")) platform.resetDemo();
        }}
        className="inline-flex items-center gap-1 font-medium text-ink underline-offset-4 hover:underline"
      >
        <RotateCcw aria-hidden className="size-3.5" />
        Reset
      </button>
    </p>
  );
}
