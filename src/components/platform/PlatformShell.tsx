"use client";

import { useClerk } from "@clerk/nextjs";
import { ArrowRight, FlaskConical, LogIn, LogOut, RotateCcw, UserRound } from "lucide-react";
import { useEffect, type ReactNode } from "react";
import { AccountError } from "@/components/auth/AccountError";
import { ROLE_HOME, useAccount } from "@/components/auth/useAccount";
import { Button } from "@/components/ui/Button";
import { Skeleton } from "@/components/ui/Skeleton";
import { Container } from "@/components/ui/SectionHeading";
import { clerkEnabled } from "@/lib/authMode";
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

/** Who each dashboard is for, and what the other kinds of account are called. */
const ROLE_FOR: Record<Role, { page: string; you: string; home: string }> = {
  member: { page: "This page is for people looking for work", you: "a member", home: "Go to my profile" },
  employer: { page: "This page is for companies", you: "a company", home: "Go to my hiring dashboard" },
  admin: { page: "This page is for the Job Rotator team", you: "an admin", home: "Go to the admin view" },
};

function useDemoSignOut() {
  return () => platform.signOut();
}

function useClerkSignOut(to = "/") {
  const { signOut } = useClerk();
  return () => void signOut({ redirectUrl: to });
}

/** Signs out of whichever sign-in the site is using, then opens `to` (the home page). Picked once per build, like useAccount. */
export const useSignOut: (to?: string) => () => void = clerkEnabled ? useClerkSignOut : useDemoSignOut;

/** The dashboards' sign-out button, on the dark header. */
export function SignOutButton() {
  const signOut = useSignOut();
  return (
    <Button variant="outline-light" size="sm" onClick={signOut}>
      <LogOut aria-hidden className="size-4" />
      Sign out
    </Button>
  );
}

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

/**
 * The signed-in area when the site runs on the API (Clerk on). Shows a
 * skeleton until Clerk and the role are known, then the dashboard for the
 * right role, or a sign-in card. There is no demo note here: this is real data.
 */
export function RemoteShell({ role, children }: { role: Role; children: ReactNode }) {
  const account = useAccount();
  return (
    <Container className="pt-6 pb-12 sm:pt-10">
      {account.error ? (
        <div className="mx-auto mt-10 max-w-lg">
          <AccountError message={account.error} onRetry={account.retry} />
        </div>
      ) : !account.ready ? (
        <DashboardSkeleton role={role} />
      ) : account.signedIn && account.role === role ? (
        <div className="content-in">{children}</div>
      ) : !account.signedIn ? (
        <SignInCard role={role} />
      ) : account.role || role === "admin" ? (
        <WrongAccountCard page={role} mine={account.role} />
      ) : (
        <NoProfileCard page={role} name={account.name} />
      )}
    </Container>
  );
}

function MessageCard({ icon, title, body, children }: { icon: ReactNode; title: string; body: ReactNode; children: ReactNode }) {
  return (
    <div className="mx-auto mt-10 max-w-lg animate-rise rounded-[1.125rem] border border-line bg-paper p-7 text-center sm:p-10">
      <span className="mx-auto grid size-14 place-items-center rounded-full bg-ink text-paper">{icon}</span>
      <h1 className="mt-6 font-display text-3xl font-bold tracking-[-0.04em]">{title}</h1>
      <p className="mt-3 text-ink-soft">{body}</p>
      <div className="mt-7 flex flex-col gap-2">{children}</div>
    </div>
  );
}

export function SignInCard({ role }: { role: Role }) {
  const copy = ROLE_COPY[role];
  return (
    <MessageCard icon={<LogIn aria-hidden className="size-6" />} title={copy.title} body={copy.body}>
      <Button size="lg" href={`/signin?next=${ROLE_HOME[role]}`} className="w-full">
        Sign in
      </Button>
      {copy.signup && (
        <Button size="lg" variant="outline" href={copy.signup.href} className="w-full">
          {copy.signup.label}
        </Button>
      )}
    </MessageCard>
  );
}

/** Signed in, with no member or company profile yet: the next step is making one, not signing in again. */
function NoProfileCard({ page, name }: { page: "member" | "employer"; name: string }) {
  const signOut = useSignOut(`/signin?next=${ROLE_HOME[page]}`);
  const first = name.trim().split(/\s+/)[0];
  const work = { href: "/join", label: "Create my work profile" };
  const hire = { href: "/register", label: "Register my company" };
  const [main, other] = page === "member" ? [work, hire] : [hire, work];
  return (
    <MessageCard
      icon={<UserRound aria-hidden className="size-6" />}
      title={first ? `One more step, ${first}` : "One more step"}
      body={
        page === "member"
          ? "You are signed in. Now tell us your skills and when you can work, and we will put you in line."
          : "You are signed in. Now tell us about your company, and you can post your first opening."
      }
    >
      <Button size="lg" href={main.href} className="w-full">
        {main.label}
        <ArrowRight aria-hidden className="size-4" />
      </Button>
      <Button size="lg" variant="outline" href={other.href} className="w-full">
        {other.label} instead
      </Button>
      <button type="button" onClick={signOut} className="mt-3 text-sm font-medium text-ink underline-offset-4 hover:underline">
        Use a different account
      </button>
    </MessageCard>
  );
}

/** Signed in with another kind of account: back to their own dashboard, or sign in as someone else. */
function WrongAccountCard({ page, mine }: { page: Role; mine: Role | null }) {
  const signOut = useSignOut(`/signin?next=${ROLE_HOME[page]}`);
  return (
    <MessageCard
      icon={<LogIn aria-hidden className="size-6" />}
      title={ROLE_FOR[page].page}
      body={mine ? `You are signed in as ${ROLE_FOR[mine].you}, and each account is one kind only.` : "The account you are signed in with does not have access."}
    >
      <Button size="lg" href={mine ? ROLE_HOME[mine] : "/"} className="w-full">
        {mine ? ROLE_FOR[mine].home : "Go to the home page"}
      </Button>
      <Button size="lg" variant="outline" onClick={signOut} className="w-full">
        <LogOut aria-hidden className="size-4" />
        Sign out and use another account
      </Button>
    </MessageCard>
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
