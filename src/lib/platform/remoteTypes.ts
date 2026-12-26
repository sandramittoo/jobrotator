import type { components } from "@/lib/api-types/api";
import type { CvData } from "@/lib/cv";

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
 * their working profile. First name and last initial, never contact details,
 * the private groups or the membership plan.
 */
export type MemberCardView = {
  name: string;
  memberSince: string;
  status: S["MemberStatus"];
  agreementSignedAt: string | null;
  agreementVersion: number | null;
  phoneVerified: boolean;
  headline: string;
  about: string;
  location: string;
  anyLocation: boolean;
  skills: { field: string; title: string; years: number }[];
  kinds: S["WorkKind"][];
  hours: "full" | "part" | "either";
  /** Null when they can start now. */
  availableFrom: string | null;
  resumeOnFile: boolean;
  credentials: { kind: S["CredentialKind"]; name: string; issuer: string; year: string; expires: string | null; verified: boolean }[];
  /** One entry for each role at each company; turns in the same rotation count as stints. End is null while they are still on it. */
  work: { title: string; employer: string; start: string; end: string | null; stints: number; reference: boolean; hired: boolean }[];
  placements: number;
  references: number;
  daysWorked: number;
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
  /** The company has not accepted them into the rotation group yet; place is 0 until it does. */
  inReview: boolean;
};
/** A stint the member has booked or is working, first and last day inclusive. */
export type MemberStint = { openingId: string; title: string; employer: string; start: string; end: string };
export type MyMember = { member: ApiMember; lines: MemberLine[]; stints: MemberStint[] };
/** An open role a member can apply to, or has applied to; inLine once the application has put them in its line. */
export type RoleToApply = { opening: OpeningSummary; employer: string; applied: boolean; inLine: boolean; inReview: boolean };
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
  /** When the company paid it to Job Rotator. Null until it does. */
  fundedAt: string | null;
};

/** Whether anything can be paid for here, and whether it is only a test. */
export type CheckoutConfig = { enabled: boolean; testMode: boolean };

/** A member's paid membership as Stripe has it (null when they have never paid), and their receipts. */
export type MySubscription = {
  subscription: {
    plan: S["MembershipId"];
    status: string;
    /** False once it has ended. */
    live: boolean;
    monthlyCents: number;
    currentPeriodEnd: string | null;
    /** They cancelled: it is paid to the end of the month and is not charged again. */
    cancelAtPeriodEnd: boolean;
  } | null;
  receipts: { id: string; planId: string; amountCents: number; currency: string; createdAt: string }[];
};

export type AdminPayment = {
  id: string;
  kind: "advert" | "membership" | "buyout";
  amountCents: number;
  currency: string;
  status: string;
  planId: string;
  createdAt: string;
  /** The company or member that paid. Null for an advert bought by someone with no account. */
  who: string | null;
};
export type AdminPaymentList = { payments: AdminPayment[]; totalCents: number; payingMembers: number; monthlyCents: number };

export type QueueCounts = {
  waiting: number;
  offered: number;
  accepted: number;
  passed: number;
  /** Waiting for the company to accept them into its rotation group. */
  toReview: number;
};
/** An opening without its line. The API leaves out the employer id here too. */
export type OpeningSummary = Omit<
  ApiOpening,
  "queue" | "employerId" | "applicants" | "decisions"
>;
export type OpeningWithCounts = {
  opening: OpeningSummary;
  counts: QueueCounts;
  /** How many people applied from the job board. Only in the employer's own list. */
  applications?: number;
  /** When a paid Featured listing ends, or ended. Not in the admin list. */
  featuredUntil?: string | null;
};
/** Someone who applied to an opening from the job board, as its employer sees them. */
export type JobBoardApplicant = {
  id: string;
  name: string;
  email: string;
  phone: string;
  coverNote: string;
  hasCv: boolean;
  /** Only on older applications: a CV filled in on the site instead of uploaded. */
  builtCv: Partial<CvData> | null;
  createdAt: string;
};
/** A resume to open: a five-minute link to the file. */
export type OpenResume = { url: string };
export type AdminOpening = OpeningWithCounts & { employerId: string; employerName: string };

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
