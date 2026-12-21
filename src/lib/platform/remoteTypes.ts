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
export type AdminAccess = {
  clerkId: string;
  email: string | null;
  since: string;
  you: boolean;
};

export type NewOpeningBody = S["NewOpeningInput"];
export type AdminOpeningBody = S["AdminOpeningInput"];
/** Every field is optional: what is left out stays as it is. */
export type MemberPatchBody = Partial<S["MemberPatchInput"]>;
export type NewBuyoutBody = S["NewBuyoutInput"];
export type CredentialBody = S["CredentialInput"];

/**
 * A member's QR card, as anyone who scans it sees it (TrustEndpoints.CardAsync):
 * first name and last initial, the agreement and phone checks, and only the
 * certificates staff have checked. No contact details or location.
 */
export type MemberCardView = {
  name: string;
  memberSince: string;
  status: S["MemberStatus"];
  agreementSignedAt: string | null;
  agreementVersion: number | null;
  phoneVerified: boolean;
  credentials: { name: string; issuer: string; expires: string | null }[];
  placements: number;
  references: number;
};

/** Where a member stands in a rotation group: "You are 3rd of 6". */
export type MemberTurn = { turn: number; of: number; stintWeeks: number };
/** turn is set when the member is in the role's rotation group. */
export type MemberLine = {
  openingId: string;
  title: string;
  employer: string;
  place: number;
  state: S["QueueState"];
  turn: MemberTurn | null;
};
/** A stint the member has booked or is working, first and last day inclusive. */
export type MemberStint = { openingId: string; title: string; employer: string; start: string; end: string };
export type MyMember = { member: ApiMember; lines: MemberLine[]; stints: MemberStint[] };
/** An open role a member can apply to, or has applied to; inLine once the application has put them in its line. */
export type RoleToApply = { opening: OpeningSummary; employer: string; applied: boolean; inLine: boolean };
/** A company passing on someone, as admins see it. */
export type PassView = {
  id: string;
  at: string;
  openingId: string;
  title: string;
  employer: string;
  memberId: string;
  memberName: string;
  groups: S["Group"][];
  reason: string;
};
export type FieldNiches = { field: S["Category"]; niches: string[] };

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
export type BuyoutView = ApiBuyout & {
  memberName: string;
  employerName: string;
};

export type QueueCounts = {
  waiting: number;
  offered: number;
  accepted: number;
  passed: number;
};
/** An opening without its line. The API leaves out the employer id here too. */
export type OpeningSummary = Omit<
  ApiOpening,
  "queue" | "employerId" | "applicants"
>;
export type OpeningWithCounts = {
  opening: OpeningSummary;
  counts: QueueCounts;
};
export type AdminOpening = OpeningWithCounts & { employerName: string };

export type LineEntry = S["LineEntry"];
export type EmployerActivity = S["EmployerActivity"];
export type AdminLineEntry = S["AdminLineEntry"];
export type PlacedPerson = S["PlacedPerson"];

export type AdminOverview = {
  members: { available: number; placed: number; paused: number; hired: number };
  openOpenings: number;
  offersOut: number;
  buyouts: {
    offered: number;
    accepted: number;
    declined: number;
    paid: number;
  };
  activity: { at: string; text: string }[];
};

export type AdminMemberFilter = { status?: S["MemberStatus"]; q?: string };
