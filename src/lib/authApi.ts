import type { components } from "@/lib/api-types/api";
import type { Role } from "@/lib/platform/types";

/**
 * The few API calls sign-in needs: create a member or employer profile and
 * work out which one the signed-in person has. Task 22's API client replaces
 * this file; keep callers to these three functions.
 */

type Schemas = components["schemas"];
export type NewMemberBody = Schemas["NewMemberInput"];
export type NewEmployerBody = Schemas["NewEmployerInput"];
export type NewCredentialBody = { kind: Schemas["CredentialKind"]; name: string; issuer: string; year: string; expires: string | null };

export type ApiOutcome =
  | { ok: true; status: number; data: Record<string, unknown> }
  | { ok: false; status: number; message: string; errors?: Record<string, string> };

const BASE = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/+$/, "");

/** A token getter, as Clerk's useAuth().getToken returns. */
export type GetToken = () => Promise<string | null>;

async function call(getToken: GetToken, method: "GET" | "POST", path: string, body?: unknown): Promise<ApiOutcome> {
  const token = await getToken();
  if (!token) return { ok: false, status: 401, message: "Please sign in again." };
  let res: Response;
  try {
    res = await fetch(`${BASE}${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    return { ok: false, status: 0, message: "We could not reach Job Rotator. Check your connection and try again." };
  }
  const json = (await res.json().catch(() => null)) as
    | ({ ok?: boolean; message?: string; errors?: Record<string, string> } & Record<string, unknown>)
    | null;
  if (res.ok && json?.ok !== false) return { ok: true, status: res.status, data: json ?? {} };
  return {
    ok: false,
    status: res.status,
    message: json?.message ?? "Something went wrong. Please try again.",
    errors: json?.errors,
  };
}

export function createMember(getToken: GetToken, body: NewMemberBody) {
  return call(getToken, "POST", "/v1/members", body);
}

export function addCredential(getToken: GetToken, body: NewCredentialBody) {
  return call(getToken, "POST", "/v1/me/credentials", body);
}

export function createEmployer(getToken: GetToken, body: NewEmployerBody) {
  return call(getToken, "POST", "/v1/employers", body);
}

/**
 * The role the API holds for this person, or null when they have signed up
 * with Clerk but not finished a profile. Used only when Clerk's public
 * metadata does not say yet. Admins are always named in that metadata.
 */
export async function lookUpRole(getToken: GetToken): Promise<Role | null> {
  if ((await call(getToken, "GET", "/v1/me/member")).ok) return "member";
  if ((await call(getToken, "GET", "/v1/me/employer")).ok) return "employer";
  return null;
}
