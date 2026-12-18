import type { components } from "@/lib/api-types/api";
import { ApiFailure, apiFetch, type GetToken } from "@/lib/apiClient";
import type { Role } from "@/lib/platform/types";

/**
 * The few API calls sign-in needs: create a member or employer profile and
 * work out which one the signed-in person has. They sit on apiClient's apiFetch, so there is one client.
 */

type Schemas = components["schemas"];
export type NewMemberBody = Schemas["NewMemberInput"];
export type NewEmployerBody = Schemas["NewEmployerInput"];
export type NewCredentialBody = { kind: Schemas["CredentialKind"]; name: string; issuer: string; year: string; expires: string | null };

export type ApiOutcome =
  | { ok: true; status: number; data: Record<string, unknown> }
  | { ok: false; status: number; message: string; errors?: Record<string, string> };

/** A token getter, as Clerk's useAuth().getToken returns. */
export type { GetToken };

/** The same request as apiFetch, but failures come back as a value instead of a throw. */
async function call(getToken: GetToken, method: "GET" | "POST", path: string, body?: unknown): Promise<ApiOutcome> {
  try {
    const data = await apiFetch<Record<string, unknown>>(path, { method, json: body, getToken });
    return { ok: true, status: 200, data };
  } catch (e) {
    if (e instanceof ApiFailure) return { ok: false, status: e.status, message: e.message, errors: e.errors };
    throw e;
  }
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

/** The API could not say whether this person has a profile (server error, network, misconfiguration). */
export class RoleLookupError extends Error {
  constructor(public readonly status: number, message: string) {
    super(message);
    this.name = "RoleLookupError";
  }
}

/**
 * A person with no profile of a kind gets 403 from that kind's /v1/me route
 * (the role policy fails), and 404 is treated the same way. Anything else
 * means the API did not answer the question.
 */
const NOT_THIS_ROLE = new Set([403, 404]);

/**
 * The role the API holds for this person, or null when they have signed up
 * with Clerk but not finished a profile. Used only when Clerk's public
 * metadata does not say yet. Admins are always named in that metadata.
 *
 * Returns null only when both probes say "not this role". Throws
 * RoleLookupError when either probe fails another way, so a returning
 * member is never sent to sign up again just because the API was down.
 */
export async function lookUpRole(getToken: GetToken): Promise<Role | null> {
  const probes: [Role, string][] = [
    ["member", "/v1/me/member"],
    ["employer", "/v1/me/employer"],
  ];
  for (const [role, path] of probes) {
    const res = await call(getToken, "GET", path);
    if (res.ok) return role;
    if (!NOT_THIS_ROLE.has(res.status)) throw new RoleLookupError(res.status, res.message);
  }
  return null;
}
