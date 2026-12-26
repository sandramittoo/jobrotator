/**
 * The Job Rotator platform model: members (candidates), employers, openings
 * and the rotation queue behind each opening.
 *
 * These are the shapes the backend will store. The front end talks to them
 * through `PlatformApi` (store.ts), so swapping the demo store for real API
 * calls does not touch any screen.
 */
import type { Category, Location, PayPeriod } from "@/data/jobs";

export type Role = "member" | "employer" | "admin";

export type Skill = {
  field: Category;
  /** What they actually do, in their words: "Line cook", "Payroll". */
  title: string;
  years: number;
};

/** The kinds of work someone is open to. */
export const WORK_KINDS = ["cover", "temporary", "contract", "permanent"] as const;
export type WorkKind = (typeof WORK_KINDS)[number];

export const WORK_KIND_LABELS: Record<WorkKind, { label: string; hint: string }> = {
  cover: { label: "Cover", hint: "A day to a few weeks, while someone is away" },
  temporary: { label: "Temporary", hint: "One to six months" },
  contract: { label: "Contract", hint: "A fixed term, often six months or more" },
  permanent: { label: "Permanent", hint: "An ongoing role" },
};

/**
 * Optional, private groups a member can choose to share. Used only to show
 * relevant programmes; never shown to employers and never used to rank.
 */
export const GROUPS = ["student", "senior", "volunteer", "fair-chance"] as const;
export type Group = (typeof GROUPS)[number];

export const GROUP_LABELS: Record<Group, string> = {
  student: "Student or new graduate",
  senior: "Senior or retiree",
  volunteer: "Interested in volunteering",
  "fair-chance": "Looking for a fair chance after a past record",
};

/** Degrees, diplomas, certificates and licences. */
export const CREDENTIAL_KINDS = ["degree", "diploma", "certificate", "licence"] as const;
export type CredentialKind = (typeof CREDENTIAL_KINDS)[number];

export const CREDENTIAL_KIND_LABELS: Record<CredentialKind, string> = {
  degree: "Degree",
  diploma: "Diploma",
  certificate: "Certificate",
  licence: "Licence",
};

export type Credential = {
  id: string;
  kind: CredentialKind;
  /** "Food Handler Certificate", "Bachelor of Commerce". */
  name: string;
  /** School, college or the body that issued it. */
  issuer: string;
  year: string;
  /** YYYY-MM-DD, for certificates that must be renewed. */
  expires: string | null;
  /** Checked by the Job Rotator team. */
  verified: boolean;
  /** Why the team could not accept it, until a new one is sent. */
  rejectedReason?: string | null;
  /** The uploaded proof (a PDF or photo). The demo keeps its details only. */
  proof: {
    name: string;
    size: number;
    type: string;
    uploadedAt: string;
  } | null;
};

/**
 * Certificates employers most often require, so members and employers pick
 * the same names and the rotation can match them.
 */
export const COMMON_CERTIFICATES = [
  "Food Handler Certificate",
  "Smart Serve",
  "Working at Heights",
  "WHMIS",
  "Standard First Aid and CPR",
  "Forklift Operator",
  "PSW Certificate",
  "Registered Practical Nurse licence",
  "G Driver's Licence",
  "Security Guard Licence",
  "Police Check",
] as const;

export type Placement = {
  id: string;
  openingId: string;
  title: string;
  employer: string;
  start: string;
  end: string | null;
  reference: boolean;
  /** The employer bought out the contract and hired them permanently. */
  hired?: boolean;
};

export type MemberStatus = "available" | "placed" | "paused" | "hired";

export type Member = {
  id: string;
  name: string;
  email: string;
  phone: string;
  location: Location;
  /** Willing to work outside their own city. */
  anyLocation: boolean;
  headline: string;
  about: string;
  /** Primary, second and third skill, in that order. The third is optional. */
  skills: Skill[];
  credentials: Credential[];
  kinds: WorkKind[];
  hours: "full" | "part" | "either";
  availableFrom: string;
  groups: Group[];
  /** Optional: a social worker, school placement office, friend or organisation. */
  referredBy: string;
  plan: MembershipId;
  status: MemberStatus;
  joined: string;
  /** Last time they started a placement. Longest wait goes first in a tie. */
  lastPlaced: string | null;
  placements: Placement[];
  /** The agreement as the member signed it; null until they sign. Nobody is offered work before signing. */
  agreement: SignedAgreement | null;
  /** When Clerk confirmed the phone number by text code; null until then. One confirmed number per person. */
  phoneVerifiedAt: string | null;
  /** The resume on their profile. The demo keeps none. */
  resume?: ResumeMeta | null;
};

/** A member's resume, an uploaded file. */
export type ResumeMeta = {
  name: string;
  size: number;
  uploadedAt: string;
  /** Anyone who scans their card can open it. */
  onCard: boolean;
};

/** The member agreement as signed: which version, the full name typed as the signature, and when. */
export type SignedAgreement = {
  version: number;
  signedName: string;
  signedAt: string;
};

/** A published version of the member agreement. Every version is kept. */
export type Agreement = {
  version: number;
  title: string;
  body: string;
  publishedAt: string;
};

export type Employer = {
  id: string;
  name: string;
  contact: string;
  email: string;
  location: Location;
  joined: string;
};

export const COVER_REASONS = [
  "Sick day",
  "Vacation",
  "Family care",
  "Parental leave",
  "Sabbatical",
  "Bereavement",
  "Other",
] as const;
export type CoverReason = (typeof COVER_REASONS)[number];

export type OpeningStatus = "open" | "filled" | "paused" | "closed";

/** "skipped": the company passed on this person, with a reason that admins can read. */
export type QueueState =
  "waiting" | "offered" | "accepted" | "declined" | "expired" | "skipped";

export type QueueEntry = {
  memberId: string;
  /** 0 = matched on their primary skill, 1 = second, 2 = third. */
  tier: 0 | 1 | 2;
  sameCity: boolean;
  state: QueueState;
  offeredAt: string | null;
  respondBy: string | null;
  respondedAt: string | null;
  /** A yes to a rotation role books a stint, first and last day inclusive. */
  stintStart?: string | null;
  stintEnd?: string | null;
};

/**
 * A role worked in turns: a group of 5 to 7 people each works a stint of 2 to
 * 13 weeks, then goes to the back of the line and can rotate again.
 */
export type RotationPlan = { groupSize: number; stintWeeks: number };

export const ROTATION_LIMITS = {
  minGroup: 5,
  maxGroup: 7,
  minWeeks: 2,
  maxWeeks: 13,
} as const;

/** A member who asked to join one role's line, which can take them outside their usual niche. */
export type Application = { memberId: string; appliedAt: string };

/** The company's answer on one person for a rotation role: in the group or not. It lasts until the company changes it. */
export type Decision = { memberId: string; accepted: boolean; at: string };

/** A company passing on the next person, with its reason. Only admins read these. */
export type Pass = {
  id: string;
  openingId: string;
  employerId: string;
  memberId: string;
  reason: string;
  at: string;
};

export type Opening = {
  id: string;
  employerId: string;
  title: string;
  field: Category;
  kind: WorkKind;
  /** Only for cover: why the regular person is stepping away. */
  coverReason: CoverReason | null;
  location: Location;
  workplace: "On-site" | "Hybrid" | "Remote";
  hours: "full" | "part";
  start: string;
  end: string | null;
  pay: { amount: number; period: PayPeriod } | null;
  summary: string;
  requirements: string[];
  /** Certificates or licences someone must hold to join the line. */
  requiredCredentials: string[];
  spots: number;
  status: OpeningStatus;
  posted: string;
  /** "posted" openings were added through the site and also show on the job board. */
  origin: "seed" | "posted";
  queue: QueueEntry[];
  /** Null or missing for a one-off line (cover and the like). */
  rotation?: RotationPlan | null;
  /** When set, only people with this niche in the field match (or who applied). */
  niche?: string | null;
  /** Entry-level work: every available person in reach matches. */
  openToAnyone?: boolean;
  applicants?: Application[];
  /** Rotation roles only: who the company has accepted into the group, and who it has not. */
  decisions?: Decision[];
};

/**
 * Members are contracted to Job Rotator while they rotate. An employer who
 * wants to keep someone buys out that contract, and the buyout is paid to
 * the member as startup money for the new job.
 */
export type BuyoutStatus = "offered" | "accepted" | "declined" | "paid";

export type Buyout = {
  id: string;
  memberId: string;
  employerId: string;
  /** The opening they worked, if any. */
  openingId: string | null;
  role: string;
  amount: number;
  message: string;
  status: BuyoutStatus;
  createdAt: string;
  respondedAt: string | null;
  paidAt: string | null;
};

export type MembershipId = "student" | "standard" | "senior" | "volunteer";

export type Session =
  | { role: "member"; memberId: string }
  | { role: "employer"; employerId: string }
  | { role: "admin" }
  | null;

/**
 * A sign-in. Members and employers sign in with the email on their profile;
 * the admin has its own. Passwords are stored as SHA-256 hashes, never as
 * typed. (In the demo, sample accounts share the password "demo1234".)
 */
export type Account =
  | { role: "member"; memberId: string; passwordHash: string }
  | { role: "employer"; employerId: string; passwordHash: string }
  | { role: "admin"; email: string; passwordHash: string };

export type PlatformState = {
  version: number;
  accounts: Account[];
  members: Member[];
  employers: Employer[];
  openings: Opening[];
  buyouts: Buyout[];
  session: Session;
  /** Demo only: each member's QR card code, by member id. */
  cards?: Record<string, string>;
  /** Companies passing on people, newest last. */
  passes?: Pass[];
  /** Niches admins added, by field, on top of DEFAULT_NICHES. */
  niches?: Partial<Record<Category, string[]>>;
};
