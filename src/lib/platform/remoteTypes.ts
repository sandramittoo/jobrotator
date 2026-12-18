import type { components } from "@/lib/api-types/api";

/**
 * What the API sends back. The OpenAPI document types the request bodies and
 * the domain models; the response envelopes ({ ok: true, member, ... }) are
 * written here from the endpoints.
 */
type S = components["schemas"];

export type ApiMember = S["Member"];
export type ApiEmployer = S["Employer"];
export type ApiOpening = S["Opening"];
export type ApiBuyout = S["Buyout"];
export type ApiJob = S["JobListing"];
export type ApiCredential = S["Credential"];

export type NewOpeningBody = S["NewOpeningInput"];
export type AdminOpeningBody = S["AdminOpeningInput"];
/** Every field is optional: what is left out stays as it is. */
export type MemberPatchBody = Partial<S["MemberPatchInput"]>;
export type NewBuyoutBody = S["NewBuyoutInput"];
export type CredentialBody = S["CredentialInput"];

export type MemberLine = { openingId: string; title: string; employer: string; place: number; state: S["QueueState"] };
export type MyMember = { member: ApiMember; lines: MemberLine[] };

export type Offer = {
  openingId: string;
  title: string;
  employer: string;
  location: S["Location"];
  start: string;
  end: string | null;
  pay: S["Pay"] | null;
  respondBy: string;
};

/** A buyout as a member, employer or admin lists it, with both names filled in. */
export type BuyoutView = ApiBuyout & { memberName: string; employerName: string };

export type QueueCounts = { waiting: number; offered: number; accepted: number; passed: number };
/** An opening without its line. The API leaves out the employer id here too. */
export type OpeningSummary = Omit<ApiOpening, "queue" | "employerId">;
export type OpeningWithCounts = { opening: OpeningSummary; counts: QueueCounts };
export type AdminOpening = OpeningWithCounts & { employerName: string };

export type LineEntry = S["LineEntry"];
export type EmployerActivity = S["EmployerActivity"];
export type AdminLineEntry = S["AdminLineEntry"];
export type PlacedPerson = S["PlacedPerson"];

export type AdminOverview = {
  members: { available: number; placed: number; paused: number; hired: number };
  openOpenings: number;
  offersOut: number;
  buyouts: { offered: number; accepted: number; declined: number; paid: number };
  activity: { at: string; text: string }[];
};

export type AdminMemberFilter = { status?: S["MemberStatus"]; q?: string };
