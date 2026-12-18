"use client";

import { useAuth, useUser } from "@clerk/nextjs";
import { useEffect, useState } from "react";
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
};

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
  return { ready: state !== null, signedIn: session !== null, role: session?.role ?? null, name, email };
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
  const [looked, setLooked] = useState<{ userId: string; role: Role | null } | null>(null);

  useEffect(() => {
    if (!userId || metaRole) return;
    let live = true;
    lookUpRole(() => getToken()).then(
      (role) => live && setLooked({ userId, role }),
      () => live && setLooked({ userId, role: null }),
    );
    return () => {
      live = false;
    };
  }, [userId, metaRole, getToken]);

  if (!isLoaded) return { ready: false, signedIn: false, role: null, name: "", email: "" };
  if (!isSignedIn || !user) return { ready: true, signedIn: false, role: null, name: "", email: "" };
  const lookedUp = looked?.userId === user.id ? looked : null;
  return {
    ready: metaRole !== null || lookedUp !== null,
    signedIn: true,
    role: metaRole ?? lookedUp?.role ?? null,
    name: user.fullName ?? "",
    email: user.primaryEmailAddress?.emailAddress ?? "",
  };
}

/** Picked once per build, so the hooks inside never change between renders. */
export const useAccount: () => Account = clerkEnabled ? useClerkAccount : useDemoAccount;
