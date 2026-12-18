/**
 * The remote platform's actions, named as the demo store names them. Each
 * one calls the API and then revalidates the cached lists it can change.
 * They need a token getter: the data hooks register Clerk's with
 * setTokenGetter, or pass one in `getToken`.
 */
import { mutate } from "swr";
import { apiFetch, type GetToken } from "@/lib/apiClient";
import type { components } from "@/lib/api-types/api";
import type { AdminOpeningBody, MemberPatchBody, NewBuyoutBody, NewOpeningBody } from "./remoteTypes";

type S = components["schemas"];
type Opts = { getToken?: GetToken };

/** Revalidates every cached key that starts with one of these paths. */
export function revalidate(...prefixes: string[]) {
  return mutate((key) => typeof key === "string" && prefixes.some((p) => key.startsWith(p)));
}

async function send(method: "POST" | "PATCH", path: string, json: unknown, opts: Opts | undefined, ...affected: string[]) {
  const res = await apiFetch<Record<string, unknown>>(path, { method, json, getToken: opts?.getToken });
  await revalidate(...affected);
  return res;
}

const MEMBER = ["/v1/me/member", "/v1/me/offers", "/v1/admin/members", "/v1/admin/overview"];
const OPENINGS = ["/v1/me/openings", "/v1/me/placed", "/v1/admin/openings", "/v1/admin/overview", "/v1/me/offers", "/v1/jobs"];
const BUYOUTS = ["/v1/me/buyouts", "/v1/admin/buyouts", "/v1/admin/overview", "/v1/me/member"];

/** A member says yes or no to an offer. Saying yes withdraws their other offers. */
export function respondToOffer(openingId: string, accept: boolean, opts?: Opts) {
  return send("POST", `/v1/me/offers/${openingId}`, { accept }, opts, ...MEMBER, ...OPENINGS);
}

export function updateMember(patch: MemberPatchBody, opts?: Opts) {
  return send("PATCH", "/v1/me/member", patch, opts, ...MEMBER);
}

export function setMemberStatus(status: S["MemberStatus"], opts?: Opts) {
  return send("POST", "/v1/me/member/status", { status }, opts, ...MEMBER, ...OPENINGS);
}

/** Admin: set any member's status. */
export function setMemberStatusAsAdmin(memberId: string, status: S["MemberStatus"], opts?: Opts) {
  return send("PATCH", `/v1/admin/members/${memberId}`, { status }, opts, ...MEMBER, ...OPENINGS);
}

/** Employer: posts an opening; it goes live at once and the first offers go out. */
export function postOpening(input: NewOpeningBody, opts?: Opts) {
  return send("POST", "/v1/me/openings", input, opts, ...OPENINGS);
}

/** Admin: posts an opening for an employer (or for Job Rotator itself when employerId is null). */
export function postOpeningAsAdmin(input: AdminOpeningBody, opts?: Opts) {
  return send("POST", "/v1/admin/openings", input, opts, ...OPENINGS);
}

export function setOpeningStatus(id: string, status: S["OpeningStatus"], opts?: Opts) {
  return send("PATCH", `/v1/me/openings/${id}/status`, { status }, opts, ...OPENINGS);
}

export function setOpeningStatusAsAdmin(id: string, status: S["OpeningStatus"], opts?: Opts) {
  return send("PATCH", `/v1/admin/openings/${id}/status`, { status }, opts, ...OPENINGS);
}

/** Employer: offer to buy out a member's contract and hire them permanently. */
export function offerBuyout(input: NewBuyoutBody, opts?: Opts) {
  return send("POST", "/v1/me/buyouts", input, opts, ...BUYOUTS);
}

/** Member: accept or decline a buyout. Accepting means they are hired and leave every line. */
export function respondToBuyout(id: string, accept: boolean, opts?: Opts) {
  return send("POST", `/v1/me/buyouts/${id}`, { accept }, opts, ...BUYOUTS, ...OPENINGS, ...MEMBER);
}

/** Admin: the buyout has been paid out to the member as startup money. */
export function markBuyoutPaid(id: string, opts?: Opts) {
  return send("POST", `/v1/admin/buyouts/${id}/paid`, undefined, opts, ...BUYOUTS);
}

/** Admin: mark a member's degree or certificate as checked (or not). */
export function verifyCredential(credentialId: string, verified: boolean, opts?: Opts) {
  return send("POST", `/v1/admin/credentials/${credentialId}/verify`, { verified }, opts, "/v1/admin/members", "/v1/me/member");
}
