"use client";

/**
 * The remote platform: data hooks and actions backed by the Job Rotator API.
 * Used when Clerk is on (see index.ts). The dashboards read through these
 * hooks; employers and members never see anyone else's private details
 * because the API does not send them.
 *
 * Hooks wait for the Clerk session before fetching, and refresh every 30
 * seconds so a new offer shows up without a reload.
 */
import { useAuth } from "@clerk/nextjs";
import { useEffect } from "react";
import useSWR from "swr";
import { apiFetch, setTokenGetter } from "@/lib/apiClient";
import type {
  RoleToApply,
  PassView,
  FieldNiches,
  AdminAccess,
  AdminLineEntry,
  AdminMemberFilter,
  AdminOpening,
  AdminOverview,
  ApiBuyout,
  ApiEmployer,
  ApiJob,
  ApiMember,
  BuyoutView,
  EmployerActivity,
  LineEntry,
  MemberCardView,
  MyMember,
  Offer,
  OpeningWithCounts,
  PlacedPerson,
} from "./remoteTypes";
import type { Agreement } from "./types";

export * from "./remoteActions";
export type * from "./remoteTypes";

const REFRESH_MS = 30_000;

/** Registers Clerk's token getter for the actions, and says whether a session is ready. */
function useSession() {
  const { getToken, isLoaded, isSignedIn } = useAuth();
  useEffect(() => {
    setTokenGetter(() => getToken());
    return () => setTokenGetter(null);
  }, [getToken]);
  return { getToken: () => getToken(), ready: isLoaded && !!isSignedIn };
}

/** One signed-in read, kept fresh. `key` null waits (no session, or a parameter not known yet). */
function useApi<T>(key: string | null, refresh = true) {
  const { getToken, ready } = useSession();
  return useSWR<T>(ready ? key : null, (path: string) => apiFetch<T>(path, { getToken }), {
    refreshInterval: refresh ? REFRESH_MS : 0,
  });
}

function pick<T, K extends keyof T>(res: ReturnType<typeof useApi<T>>, k: K) {
  return { ...res, data: res.data?.[k] };
}

/* ---------- member ---------- */

export const useMyMember = () => useApi<MyMember>("/v1/me/member");
export const useMyOffers = () =>
  pick(useApi<{ offers: Offer[] }>("/v1/me/offers"), "offers");
/** The member's QR card code, made the first time it is asked for. */
export const useMyCard = () =>
  pick(useApi<{ token: string }>("/v1/me/member/card", false), "token");
/** Buyouts sent to a member, or (for an employer) the ones they sent. */
export const useMyBuyouts = () => pick(useApi<{ buyouts: BuyoutView[] }>("/v1/me/buyouts"), "buyouts");

/* ---------- employer ---------- */

export const useMyEmployer = () => pick(useApi<{ employer: ApiEmployer }>("/v1/me/employer"), "employer");
export const useMyOpenings = () => pick(useApi<{ openings: OpeningWithCounts[] }>("/v1/me/openings"), "openings");
export const useOpeningLine = (id: string | null) =>
  pick(useApi<{ line: LineEntry[] }>(id ? `/v1/me/openings/${id}/line` : null), "line");
/** What the rotation did on this employer's openings, and the offer due soonest. */
export const useEmployerActivity = () => useApi<EmployerActivity>("/v1/me/activity");
export const usePlaced = () => pick(useApi<{ placed: PlacedPerson[] }>("/v1/me/placed"), "placed");

/* ---------- admin ---------- */

/** One opening's line with full names, fetched when its admin card is opened. */
export const useAdminOpeningLine = (id: string | null) =>
  pick(useApi<{ line: AdminLineEntry[] }>(id ? `/v1/admin/openings/${id}/line` : null), "line");

export const useAdminOverview = () => useApi<AdminOverview>("/v1/admin/overview");

export function useAdminMembers(filter: AdminMemberFilter = {}) {
  const qs = new URLSearchParams();
  if (filter.status) qs.set("status", filter.status);
  if (filter.q?.trim()) qs.set("q", filter.q.trim());
  const query = qs.toString();
  return pick(useApi<{ members: ApiMember[] }>(`/v1/admin/members${query ? `?${query}` : ""}`), "members");
}

export const useAdminEmployers = () =>
  pick(
    useApi<{ employers: ApiEmployer[] }>("/v1/admin/employers"),
    "employers",
  );
export const useAdminOpenings = () =>
  pick(useApi<{ openings: AdminOpening[] }>("/v1/admin/openings"), "openings");
/** Everyone with admin access, oldest first. */
export const useAdminPasses = () =>
  pick(useApi<{ passes: PassView[] }>("/v1/admin/passes"), "passes");
/** Open roles the member can apply to, and the ones they applied to. */
export const useRolesToApply = () =>
  pick(useApi<{ roles: RoleToApply[] }>("/v1/me/member/roles"), "roles");
export const useAdmins = () =>
  pick(useApi<{ admins: AdminAccess[] }>("/v1/admin/admins", false), "admins");
export const useAdminBuyouts = () =>
  pick(useApi<{ buyouts: BuyoutView[] }>("/v1/admin/buyouts"), "buyouts");

/* ---------- public ---------- */

function usePublic<T>(key: string | null) {
  return useSWR<T>(key, (path: string) => apiFetch<T>(path, { auth: false }), {
    refreshInterval: 0,
  });
}

/** The current member agreement, or one version of it. */
export const useAgreement = (version?: number) =>
  pick(
    usePublic<{ agreement: Agreement }>(
      version ? `/v1/agreements/${version}` : "/v1/agreement",
    ),
    "agreement",
  );

/** Every field's niches, admin additions included. Null key (no request) when the site runs without the API. */
export const useNiches = (enabled: boolean) =>
  pick(
    usePublic<{ niches: FieldNiches[] }>(enabled ? "/v1/niches" : null),
    "niches",
  );

/** A member card, as whoever scanned its QR code sees it. */
export const useCard = (token: string) =>
  pick(
    usePublic<{ card: MemberCardView }>(
      `/v1/cards/${encodeURIComponent(token)}`,
    ),
    "card",
  );

/**
 * The API's job listings only. The labelled sample listings are merged in by
 * the job board, not here, so this never hides what the API holds.
 */
export function useJobs() {
  return pick(
    useSWR<{ jobs: ApiJob[] }>("/v1/jobs", (path: string) => apiFetch<{ jobs: ApiJob[] }>(path, { auth: false }), {
      refreshInterval: 0,
    }),
    "jobs",
  );
}

export type { ApiBuyout };
