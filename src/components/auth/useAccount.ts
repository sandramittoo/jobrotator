"use client";

import { useAuth, useUser } from "@clerk/nextjs";
import { useCallback } from "react";
import useSWR from "swr";
import { lookUpRole } from "@/lib/authApi";
import { clerkEnabled } from "@/lib/authMode";
import { currentEmployer, currentMember, usePlatform } from "@/lib/platform/store";
import type { Role } from "@/lib/platform/types";

/** Who is signed in, the same shape whichever sign-in the site is using. */
export type Account = {
  /** False until we know whether anyone is signed in, and as what. */
  ready: boolean;
  signedIn: boolean;
  /** Null when signed in with Clerk but no member or employer profile exists yet. */
  role: Role | null;
  name: string;
  email: string;
  /** Set when the API could not say whether a profile exists; nothing should route on `role` then. */
  error: string;
  /** Asks the API again after an error. */
  retry: () => void;
  /**
   * Reloads the signed-in user after a profile is created, so the new role
   * is seen at once (header, redirects) instead of the stale "no profile".
   */
  refresh: () => Promise<void>;
};

const noop = () => {};
const done = async () => {};

export const ROLE_HOME: Record<Role, string> = { member: "/account", employer: "/hire", admin: "/admin" };

const ROLES: readonly Role[] = ["member", "employer", "admin"];

function asRole(v: unknown): Role | null {
  return ROLES.includes(v as Role) ? (v as Role) : null;
}

/** Demo mode: the session in the in-browser store. */
function useDemoAccount(): Account {
  const state = usePlatform();
  const session = state?.session ?? null;
  const name = state
    ? (currentMember(state)?.name ?? currentEmployer(state)?.name ?? (session?.role === "admin" ? "Admin" : ""))
    : "";
  const email = state ? (currentMember(state)?.email ?? currentEmployer(state)?.email ?? "") : "";
  return {
    ready: state !== null,
    signedIn: session !== null,
    role: session?.role ?? null,
    name,
    email,
    error: "",
    retry: noop,
    refresh: done,
  };
}

/**
 * Clerk: the signed-in user, with the role the API wrote to their public
 * metadata. If the metadata has no role yet, the API is asked directly.
 */
function useClerkAccount(): Account {
  const { isLoaded, isSignedIn, user } = useUser();
  const { getToken } = useAuth();
  const userId = user?.id ?? null;
  const metaRole = asRole(user?.publicMetadata?.role);
  // Shared by everything on the page that asks (header, reminder, page), so the API is asked once.
  const looked = useSWR<Role | null, unknown>(
    userId && !metaRole ? ["account-role", userId] : null,
    () => lookUpRole(() => getToken()),
    { shouldRetryOnError: false, revalidateOnFocus: false, revalidateOnReconnect: false },
  );
  const ask = looked.mutate;

  const retry = useCallback(() => void ask().catch(noop), [ask]);

  // A failed reload must not undo a profile that was just saved: asking the API again finds the role either way.
  const refresh = useCallback(async () => {
    await user?.reload().catch(noop);
    await ask().catch(noop);
  }, [user, ask]);

  if (!isLoaded) return { ready: false, signedIn: false, role: null, name: "", email: "", error: "", retry, refresh };
  if (!isSignedIn || !user)
    return { ready: true, signedIn: false, role: null, name: "", email: "", error: "", retry, refresh };
  const failed = metaRole === null && looked.error !== undefined;
  return {
    // Trying again after an error counts as not knowing yet.
    ready: metaRole !== null || looked.data !== undefined || (failed && !looked.isValidating),
    signedIn: true,
    role: metaRole ?? looked.data ?? null,
    name: user.fullName ?? "",
    email: user.primaryEmailAddress?.emailAddress ?? "",
    error: !failed || looked.isValidating ? "" : looked.error instanceof Error && looked.error.message ? looked.error.message : "Please try again.",
    retry,
    refresh,
  };
}

/** Picked once per build, so the hooks inside never change between renders. */
export const useAccount: () => Account = clerkEnabled ? useClerkAccount : useDemoAccount;
