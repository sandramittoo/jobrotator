/**
 * The remote platform's actions, named as the demo store names them. Each
 * one calls the API and then revalidates the cached lists it can change.
 * They need a token getter: the data hooks register Clerk's with
 * setTokenGetter, or pass one in `getToken`.
 */
import { mutate } from "swr";
import { apiFetch, type GetToken } from "@/lib/apiClient";
import type { components } from "@/lib/api-types/api";
import type {
  AdminOpeningBody,
  CredentialBody,
  MemberPatchBody,
  NewBuyoutBody,
  NewOpeningBody,
  OpenResume,
} from "./remoteTypes";
import type { Agreement } from "./types";

type S = components["schemas"];
type Opts = { getToken?: GetToken };

/** Revalidates every cached key that starts with one of these paths. */
export function revalidate(...prefixes: string[]) {
  return mutate((key) => typeof key === "string" && prefixes.some((p) => key.startsWith(p)));
}

async function send(method: "POST" | "PATCH" | "DELETE", path: string, json: unknown, opts: Opts | undefined, ...affected: string[]) {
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
  // A new plan changes what a paying member is charged.
  return send("PATCH", "/v1/me/member", patch, opts, ...MEMBER, "/v1/me/subscription");
}

export function setMemberStatus(status: S["MemberStatus"], opts?: Opts) {
  return send("POST", "/v1/me/member/status", { status }, opts, ...MEMBER, ...OPENINGS);
}

/** Admin: set any member's status. */
export function setMemberStatusAsAdmin(
  memberId: string,
  status: S["MemberStatus"],
  opts?: Opts,
) {
  return send(
    "PATCH",
    `/v1/admin/members/${memberId}`,
    { status },
    opts,
    ...MEMBER,
    ...OPENINGS,
  );
}

/**
 * Member: sign the current agreement by typing their full name, which must
 * match the name on their profile. Signing (with a confirmed phone) puts them
 * into the lines.
 */
export function signAgreement(
  version: number,
  signedName: string,
  opts?: Opts,
) {
  return send(
    "POST",
    "/v1/me/member/agreement",
    { version, signedName },
    opts,
    ...MEMBER,
    ...OPENINGS,
  );
}

/**
 * Member: Clerk has confirmed this number by text code. The API asks Clerk
 * itself, and refuses a number already on another account.
 */
export function confirmPhone(phone: string, opts?: Opts) {
  return send(
    "POST",
    "/v1/me/member/phone",
    { phone },
    opts,
    ...MEMBER,
    ...OPENINGS,
  );
}

/** Member: a new QR card code. The old code stops working at once. */
export function resetCard(opts?: Opts) {
  return send(
    "POST",
    "/v1/me/member/card/reset",
    undefined,
    opts,
    "/v1/me/member/card",
  ) as Promise<{ token: string }>;
}

/**
 * Admin: publish a new version of the member agreement. With
 * everyoneSignsAgain, every member signs it before their next yes; without,
 * it is a wording fix and signatures stand.
 */
export function publishAgreement(
  input: S["PublishAgreementInput"],
  opts?: Opts,
) {
  // Asking everyone to sign again changes who is in line, so the lists are refreshed too.
  return send(
    "POST",
    "/v1/admin/agreement",
    input,
    opts,
    "/v1/agreement",
    ...MEMBER,
    ...OPENINGS,
  ) as Promise<{ agreement: Agreement }>;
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

/** Admin: give someone who has signed up admin access, by the email they signed up with. */
export function grantAdmin(email: string, opts?: Opts) {
  return send(
    "POST",
    "/v1/admin/admins",
    { email },
    opts,
    "/v1/admin/admins",
  ) as Promise<{ email: string }>;
}

/** Admin: take someone's admin access away. It ends at once. Nobody can remove themselves. */
export function revokeAdmin(clerkId: string, opts?: Opts) {
  return send(
    "DELETE",
    `/v1/admin/admins/${encodeURIComponent(clerkId)}`,
    undefined,
    opts,
    "/v1/admin/admins",
  );
}

const CREDENTIALS = ["/v1/me/member", "/v1/me/offers", "/v1/admin/members"];

/** Member: add a degree, diploma, certificate or licence. It starts unchecked. */
export async function addCredential(input: CredentialBody, opts?: Opts) {
  return send("POST", "/v1/me/credentials", input, opts, ...CREDENTIALS) as Promise<{ credential: { id: string } }>;
}

/** Member: change a credential's details. Its proof file stays; it goes back to unchecked. */
export function editCredential(id: string, input: CredentialBody, opts?: Opts) {
  return send("PATCH", `/v1/me/credentials/${id}`, input, opts, ...CREDENTIALS);
}

/** Member: remove a credential and its proof file. */
export function deleteCredential(id: string, opts?: Opts) {
  return send("DELETE", `/v1/me/credentials/${id}`, undefined, opts, ...CREDENTIALS);
}

/** Member: upload (or replace) the proof file for a credential: a PDF, JPEG or PNG up to 5 MB. */
export async function uploadProof(id: string, file: File, opts?: Opts) {
  const form = new FormData();
  form.set("file", file, file.name);
  const res = await apiFetch<Record<string, unknown>>(`/v1/me/credentials/${id}/proof`, { method: "POST", form, getToken: opts?.getToken });
  await revalidate(...CREDENTIALS);
  return res;
}

/** Admin: a link to a member's proof file, valid for five minutes. Each read is recorded. */
export async function proofUrl(credentialId: string, opts?: Opts) {
  const res = await apiFetch<{ url: string }>(`/v1/admin/credentials/${credentialId}/proof`, { getToken: opts?.getToken });
  return res.url;
}

/* ---------- rotation groups ---------- */

/** Member: ask to join one role's line, outside their usual niche if need be. */
export function applyToRole(openingId: string, opts?: Opts) {
  return send(
    "POST",
    `/v1/me/member/applications/${openingId}`,
    undefined,
    opts,
    ...MEMBER,
  );
}

export function withdrawApplication(openingId: string, opts?: Opts) {
  return send(
    "DELETE",
    `/v1/me/member/applications/${openingId}`,
    undefined,
    opts,
    ...MEMBER,
  );
}

/**
 * Employer: accept someone into a rotation role's group, or turn them down.
 * Turning someone down needs a reason, which only Job Rotator staff read.
 */
export function decideCandidate(openingId: string, memberId: string, accept: boolean, reason?: string, opts?: Opts) {
  return send(
    "POST",
    `/v1/me/openings/${openingId}/candidates/${memberId}`,
    { accept, reason: reason ?? null },
    opts,
    ...OPENINGS,
    "/v1/me/activity",
  );
}

/** Admin: the same choice, made for the company. */
export function decideCandidateAsAdmin(openingId: string, memberId: string, accept: boolean, reason?: string, opts?: Opts) {
  return send(
    "POST",
    `/v1/admin/openings/${openingId}/candidates/${memberId}`,
    { accept, reason: reason ?? null },
    opts,
    ...OPENINGS,
    "/v1/admin/passes",
  );
}

/* ---------- resumes ---------- */

/** Member: save a resume on the profile, replacing the last one: a PDF or DOCX file, or the CV made in the builder (its saved JSON). */
export async function saveResume(resume: { file: File } | { builtCv: string }, opts?: Opts) {
  const form = new FormData();
  if ("file" in resume) form.set("file", resume.file, resume.file.name);
  else {
    form.set("cvSource", "builder");
    form.set("builtCv", resume.builtCv);
  }
  await apiFetch("/v1/me/member/resume", { method: "POST", form, getToken: opts?.getToken });
  await revalidate("/v1/me/member");
}

export function deleteResume(opts?: Opts) {
  return send("DELETE", "/v1/me/member/resume", undefined, opts, "/v1/me/member");
}

/** Each of these gives a link that lasts five minutes, or the CV itself when it was made in the builder. Company and staff reads are recorded. */
export const ownResume = (opts?: Opts) => apiFetch<OpenResume>("/v1/me/member/resume", { getToken: opts?.getToken });
export const candidateResume = (openingId: string, memberId: string, opts?: Opts) =>
  apiFetch<OpenResume>(`/v1/me/openings/${openingId}/candidates/${memberId}/resume`, { getToken: opts?.getToken });
export const memberResumeAsAdmin = (memberId: string, opts?: Opts) =>
  apiFetch<OpenResume>(`/v1/admin/members/${memberId}/resume`, { getToken: opts?.getToken });
/** Employer: the CV file someone sent with a job board application. */
export async function applicantCv(openingId: string, applicationId: string, opts?: Opts): Promise<OpenResume> {
  const res = await apiFetch<{ url: string }>(`/v1/me/openings/${openingId}/applications/${applicationId}/cv`, { getToken: opts?.getToken });
  return { url: res.url, builtCv: null };
}

/** Employer: pass on the next person in line. The reason goes to Job Rotator staff, never to the member. */
export function passOnNext(openingId: string, reason: string, opts?: Opts) {
  return send(
    "POST",
    `/v1/me/openings/${openingId}/pass`,
    { reason },
    opts,
    ...OPENINGS,
    "/v1/me/activity",
    "/v1/admin/passes",
  );
}

/** Employer: the stint under way finishes today. */
export function endStint(openingId: string, opts?: Opts) {
  return send(
    "POST",
    `/v1/me/openings/${openingId}/end-stint`,
    undefined,
    opts,
    ...OPENINGS,
    "/v1/me/activity",
  );
}

/** Admin: add a niche to a field. */
export function addNiche(field: S["Category"], name: string, opts?: Opts) {
  return send("POST", "/v1/admin/niches", { field, name }, opts, "/v1/niches");
}

/* ---------- payments ---------- */

/** Asks the API for a Stripe payment page and goes there. */
async function openCheckout(path: string, json?: unknown, opts?: Opts & { auth?: boolean }) {
  const res = await apiFetch<{ url?: string }>(path, { method: "POST", json, getToken: opts?.getToken, auth: opts?.auth });
  if (!res.url) throw new Error("We could not open the payment page. Please try again.");
  window.location.assign(res.url);
}

/** Anyone, signed in or not: buy an advert that the team then sets up. */
export const buyAdvert = (planId: string) => openCheckout("/v1/checkout/advert", { planId }, { auth: false });

/** Employer: pin one of their openings to the top of the board for 30 days. */
export const featureOpening = (openingId: string) => openCheckout("/v1/checkout/advert", { planId: "featured", openingId });

/** Member: pay for their plan each month. */
export const payMembership = () => openCheckout("/v1/me/subscription/checkout");

/** Employer: pay a buyout the member has accepted. */
export const payBuyout = (id: string) => openCheckout(`/v1/me/buyouts/${id}/checkout`);

/** Member: stop the membership at the end of the paid month, or keep it going after all. */
export function setRenewal(renew: boolean, opts?: Opts) {
  return send("PATCH", "/v1/me/subscription", { renew }, opts, "/v1/me/subscription");
}

/** Everything a payment can change. The job board is cached for a minute, so that copy is replaced first. */
export async function refreshAfterPayment() {
  await apiFetch("/v1/jobs", { auth: false, cache: "reload" }).catch(() => {});
  await revalidate("/v1/me/", "/v1/admin/", "/v1/jobs");
}
