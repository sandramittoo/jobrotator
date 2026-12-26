/**
 * The remote platform's actions, named as the demo store names them. Each
 * one calls the API and then revalidates the cached lists it can change.
 * They need a token getter: the data hooks register Clerk's with
 * setTokenGetter, or pass one in `getToken`.
 */
import { mutate } from "swr";
import { apiFetch, apiFile, type GetToken } from "@/lib/apiClient";
import type { components } from "@/lib/api-types/api";
import type {
  AdminOpeningBody,
  CredentialBody,
  MemberPatchBody,
  NewBuyoutBody,
  NewOpeningBody,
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

/** Employer: open, pause or close a role. `endWork`, only with closed, also ends or calls off the work people said yes to. */
export function setOpeningStatus(id: string, status: S["OpeningStatus"], endWork = false, opts?: Opts) {
  return send("PATCH", `/v1/me/openings/${id}/status`, { status, endWork }, opts, ...OPENINGS);
}

/** Employer: change a role that is still running. The people in line keep their places. Pay in cents. */
export function editOpening(id: string, changes: S["EditOpeningInput"], opts?: Opts) {
  return send("PATCH", `/v1/me/openings/${id}`, changes, opts, ...OPENINGS);
}

/** Employer: offer a role again to everyone whose offer ran out before they answered. */
export function offerAgain(id: string, opts?: Opts) {
  return send("POST", `/v1/me/openings/${id}/offer-again`, undefined, opts, ...OPENINGS, "/v1/me/activity");
}

/** Employer: end someone's work today, call it off before it starts, or say they never came. They are told. */
export function endWorkFor(openingId: string, memberId: string, notStarted: boolean, opts?: Opts) {
  return send("POST", `/v1/me/openings/${openingId}/people/${memberId}/end`, { notStarted }, opts, ...OPENINGS, "/v1/me/activity");
}

/** Employer: vouch for someone's work in one placement. It cannot be taken back. */
export function giveReference(placementId: string, opts?: Opts) {
  return send("POST", `/v1/me/placed/${placementId}/reference`, undefined, opts, "/v1/me/placed");
}

export function updateEmployer(changes: Pick<S["Employer"], "name" | "contact" | "location">, opts?: Opts) {
  return send("PATCH", "/v1/me/employer", changes, opts, "/v1/me/employer", "/v1/jobs", "/v1/admin/employers");
}

export function setOpeningStatusAsAdmin(id: string, status: S["OpeningStatus"], endWork = false, opts?: Opts) {
  return send("PATCH", `/v1/admin/openings/${id}/status`, { status, endWork }, opts, ...OPENINGS);
}

/** Employer: offer to buy out a member's contract and hire them permanently. */
export function offerBuyout(input: NewBuyoutBody, opts?: Opts) {
  return send("POST", "/v1/me/buyouts", input, opts, ...BUYOUTS);
}

/** Employer: take back a buyout nobody has answered yet. */
export function withdrawBuyout(id: string, opts?: Opts) {
  return send("DELETE", `/v1/me/buyouts/${id}`, undefined, opts, ...BUYOUTS);
}

/** Admin: call off a buyout that was accepted and never paid. The member goes back to their lines. */
export function callOffBuyout(id: string, opts?: Opts) {
  return send("DELETE", `/v1/admin/buyouts/${id}`, undefined, opts, ...BUYOUTS, ...MEMBER, ...OPENINGS);
}

/** Member: accept or decline a buyout. Accepting means they are hired and leave every line. */
export function respondToBuyout(id: string, accept: boolean, opts?: Opts) {
  return send("POST", `/v1/me/buyouts/${id}`, { accept }, opts, ...BUYOUTS, ...OPENINGS, ...MEMBER);
}

/** Admin: the buyout has been paid out to the member as startup money. */
export function markBuyoutPaid(id: string, opts?: Opts) {
  return send("POST", `/v1/admin/buyouts/${id}/paid`, undefined, opts, ...BUYOUTS);
}

/** Admin: mark a member's degree or certificate as checked (or not). They read the reason when it was not accepted. */
export function verifyCredential(credentialId: string, verified: boolean, reason?: string, opts?: Opts) {
  return send("POST", `/v1/admin/credentials/${credentialId}/verify`, { verified, reason: reason ?? null }, opts, "/v1/admin/members", "/v1/me/member");
}

/** Admin: a message from the site's forms has been dealt with, or has not after all. */
export function markHandled(id: string, handled: boolean, opts?: Opts) {
  return send("PATCH", `/v1/admin/submissions/${id}`, { handled }, opts, "/v1/admin/submissions");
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

/** Admin: a member's proof file. Each read is recorded. */
export const proofFile = (credentialId: string, opts?: Opts) =>
  apiFile(`/v1/admin/credentials/${credentialId}/proof`, { getToken: opts?.getToken });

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

/** Member: save a resume on the profile, a PDF or DOCX file, replacing the last one. */
export async function saveResume(file: File, opts?: Opts) {
  const form = new FormData();
  form.set("file", file, file.name);
  await apiFetch("/v1/me/member/resume", { method: "POST", form, getToken: opts?.getToken });
  await revalidate("/v1/me/member");
}

export function deleteResume(opts?: Opts) {
  return send("DELETE", "/v1/me/member/resume", undefined, opts, "/v1/me/member");
}

/** Member: whether anyone who scans their card can open their resume. */
export function setResumeOnCard(onCard: boolean, opts?: Opts) {
  return send("PATCH", "/v1/me/member/resume", { onCard }, opts, "/v1/me/member", "/v1/cards/");
}

/** Each of these is the file itself. Company, staff and card reads are recorded. */
export const ownResume = (opts?: Opts) => apiFile("/v1/me/member/resume", { getToken: opts?.getToken });
export const candidateResume = (openingId: string, memberId: string, opts?: Opts) =>
  apiFile(`/v1/me/openings/${openingId}/candidates/${memberId}/resume`, { getToken: opts?.getToken });
export const memberResumeAsAdmin = (memberId: string, opts?: Opts) =>
  apiFile(`/v1/admin/members/${memberId}/resume`, { getToken: opts?.getToken });
/** Employer: the CV file someone sent with a job board application. */
export const applicantCv = (openingId: string, applicationId: string, opts?: Opts) =>
  apiFile(`/v1/me/openings/${openingId}/applications/${applicationId}/cv`, { getToken: opts?.getToken });
/** Anyone with the card, signed in or not, while its owner shows their resume on it. */
export const cardResume = (token: string) => apiFile(`/v1/cards/${encodeURIComponent(token)}/resume`, { auth: false });

/** Member: end work early, or give it up before it starts. `notStarted` only counts on its first day. The company is told. */
export function leaveWork(openingId: string, input: { notStarted: boolean; reason: string }, opts?: Opts) {
  return send(
    "POST",
    `/v1/me/member/work/${openingId}/leave`,
    { notStarted: input.notStarted, reason: input.reason.trim() || null },
    opts,
    ...MEMBER,
    ...OPENINGS,
  ) as Promise<{ lastDay: string | null }>;
}

/** Member: out of a role's line, and not offered it again unless they apply. */
export function leaveLine(openingId: string, opts?: Opts) {
  return send("POST", `/v1/me/member/lines/${openingId}/leave`, undefined, opts, ...MEMBER, ...OPENINGS);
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

/** Asks the API for a page on Stripe and goes there. */
async function openCheckout(path: string, json?: unknown, opts?: Opts & { auth?: boolean }) {
  const res = await apiFetch<{ url?: string }>(path, { method: "POST", json, getToken: opts?.getToken, auth: opts?.auth });
  if (!res.url) throw new Error("We could not open Stripe's page. Please try again.");
  window.location.assign(res.url);
}

/** Anyone, signed in or not: buy an advert that the team then sets up. */
export const buyAdvert = (planId: string) => openCheckout("/v1/checkout/advert", { planId }, { auth: false });

/** Employer: pin one of their openings to the top of the board for 30 days. */
export const featureOpening = (openingId: string) => openCheckout("/v1/checkout/advert", { planId: "featured", openingId });

/** Member: pay for their plan each month. */
export const payMembership = () => openCheckout("/v1/me/subscription/checkout");

/** Member: Stripe's page for changing the card their membership is paid with. */
export const openCardPage = () => openCheckout("/v1/me/subscription/card");

/** Employer: pay a buyout the member has accepted. */
export const payBuyout = (id: string) => openCheckout(`/v1/me/buyouts/${id}/checkout`);

/** Member: stop the membership at the end of the paid month, or keep it going after all. */
export function setRenewal(renew: boolean, opts?: Opts) {
  return send("PATCH", "/v1/me/subscription", { renew }, opts, "/v1/me/subscription");
}

/** The PDF behind something they paid for. */
export const receiptFile = (id: string, opts?: Opts) => apiFile(`/v1/me/receipts/${id}`, { getToken: opts?.getToken });
export const receiptAsAdmin = (paymentId: string, opts?: Opts) => apiFile(`/v1/admin/payments/${paymentId}/receipt`, { getToken: opts?.getToken });
/** For whoever just came back from paying, signed in or not. It names nobody. */
export const sessionReceipt = (sessionId: string) => apiFile(`/v1/checkout/sessions/${encodeURIComponent(sessionId)}/receipt`, { auth: false });

/** Member: Stripe's page for connecting their bank account, or for looking after one that is connected. */
export const openPayoutAccount = () => openCheckout("/v1/me/payouts/account");

/** Member: send a buyout the company has paid in to their own bank account. */
export function sendMyBuyout(id: string, opts?: Opts) {
  return send("POST", `/v1/me/buyouts/${id}/payout`, undefined, opts, ...BUYOUTS, "/v1/me/payouts");
}

/** Everything a payment can change. The job board is cached for a minute, so that copy is replaced first. */
export async function refreshAfterPayment() {
  await apiFetch("/v1/jobs", { auth: false, cache: "reload" }).catch(() => {});
  await revalidate("/v1/me/", "/v1/admin/", "/v1/jobs");
}
