/**
 * Plain conversions between what the API sends and what the screens show.
 * The API counts money in cents; the screens and forms count dollars, as
 * the demo store does. Nothing here calls the API.
 */
import type { Job } from "@/data/jobs";
import type { NewOpening } from "./store";
import type {
  AdminOpeningBody,
  ApiCredential,
  ApiJob,
  CredentialBody,
  MemberPatchBody,
  NewOpeningBody,
  OpeningSummary,
  PlacedPerson,
} from "./remoteTypes";
import type { Credential, Member, Opening } from "./types";

export const toCents = (dollars: number) => Math.round(dollars * 100);
export const toDollars = (cents: number) => cents / 100;

type ApiPay = {
  amount: number;
  period: NonNullable<Opening["pay"]>["period"];
} | null;

export function payFromApi(pay: ApiPay): Opening["pay"] {
  return pay ? { amount: toDollars(pay.amount), period: pay.period } : null;
}

export function payToApi(pay: Opening["pay"]): ApiPay {
  return pay ? { amount: toCents(pay.amount), period: pay.period } : null;
}

/** An opening from the form, as an employer posts it (the API knows whose it is). */
export function openingToApi(input: NewOpening): NewOpeningBody {
  const { employerId: _employerId, ...rest } = input;
  void _employerId;
  return { ...rest, ...matching(input), pay: payToApi(input.pay) };
}

/** An opening from the form, as the admin posts it for an employer. */
export function adminOpeningToApi(input: NewOpening): AdminOpeningBody {
  return { ...input, ...matching(input), pay: payToApi(input.pay) };
}

/** A one-off line matched on the whole field unless the form says otherwise. */
function matching(input: NewOpening) {
  return {
    rotation: input.rotation ?? null,
    niche: input.niche || null,
    openToAnyone: input.openToAnyone ?? false,
  };
}

/** What an opening card shows: the opening without its line, pay in dollars. */
export type CardOpening = Omit<Opening, "queue" | "employerId">;

export function summaryToCard(s: OpeningSummary): CardOpening {
  return { ...s, pay: payFromApi(s.pay) };
}

/** A job board listing from the API, salary in dollars. */
export function jobFromApi(j: ApiJob): Job {
  const { salary, ...rest } = j;
  return {
    ...rest,
    salary: salary ? { min: toDollars(salary.minCents), max: toDollars(salary.maxCents), period: salary.period } : undefined,
  };
}

/** Someone who has worked for an employer, as the employer may see them: first name only. */
export type PlacedMember = {
  memberId: string;
  firstName: string;
  roles: string[];
  since: string;
};

/** The employer's placements grouped by person, latest start first. */
export function peopleFromPlaced(placed: PlacedPerson[]): PlacedMember[] {
  const byId = new Map<string, PlacedMember>();
  for (const p of [...placed].sort((a, b) => b.start.localeCompare(a.start))) {
    const existing = byId.get(p.memberId);
    if (!existing) byId.set(p.memberId, { memberId: p.memberId, firstName: p.firstName, roles: [p.title], since: p.start });
    else if (!existing.roles.includes(p.title)) existing.roles.push(p.title);
  }
  return [...byId.values()];
}

type MemberInput = Omit<
  Member,
  | "id"
  | "status"
  | "joined"
  | "lastPlaced"
  | "placements"
  | "agreement"
  | "phoneVerifiedAt"
>;

/**
 * The profile editor's fields as a PATCH. Email is the sign-in's and the
 * plan has its own tab; credentials have their own routes.
 */
export function memberPatchFromInput(input: MemberInput): MemberPatchBody {
  return {
    name: input.name,
    phone: input.phone,
    location: input.location,
    anyLocation: input.anyLocation,
    headline: input.headline,
    about: input.about,
    skills: input.skills,
    kinds: input.kinds,
    hours: input.hours,
    availableFrom: input.availableFrom,
    groups: input.groups,
    referredBy: input.referredBy,
  };
}

function credentialBody(c: Credential): CredentialBody {
  return { kind: c.kind, name: c.name.trim(), issuer: c.issuer.trim(), year: c.year.trim(), expires: c.expires };
}

function sameDetails(a: ApiCredential, b: Credential) {
  const x = credentialBody(a);
  const y = credentialBody(b);
  return (
    x.kind === y.kind &&
    x.name === y.name &&
    x.issuer === y.issuer &&
    x.year === y.year &&
    x.expires === y.expires
  );
}

export type CredentialPlan = {
  /** Saved credentials to delete. */
  remove: string[];
  /** New credentials to add, each with the proof file picked for it, if any. */
  add: { body: CredentialBody; file: File | undefined }[];
  /** Saved credentials whose details changed. Editing keeps the proof file and sends it back to unchecked. */
  edit: { id: string; body: CredentialBody }[];
  /** New proof files for saved credentials. */
  upload: { id: string; file: File }[];
};

/**
 * What to send to make the saved credentials match the edited list. A changed
 * credential is edited in place, so its saved proof stays (and, as any edit
 * does, it goes back to unchecked). `files` holds the proof files picked in
 * the editor, keyed by credential id.
 */
export function credentialPlan(saved: ApiCredential[], draft: Credential[], files: Map<string, File>): CredentialPlan {
  const plan: CredentialPlan = { remove: [], add: [], edit: [], upload: [] };
  const draftIds = new Set(draft.map((c) => c.id));
  for (const s of saved) if (!draftIds.has(s.id)) plan.remove.push(s.id);
  for (const c of draft) {
    const before = saved.find((s) => s.id === c.id);
    const file = files.get(c.id);
    if (!before) plan.add.push({ body: credentialBody(c), file });
    else {
      if (!sameDetails(before, c)) plan.edit.push({ id: c.id, body: credentialBody(c) });
      if (file) plan.upload.push({ id: c.id, file });
    }
  }
  return plan;
}
