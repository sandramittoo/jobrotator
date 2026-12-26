import { z } from "zod";

const name = z
  .string()
  .trim()
  .min(2, "Please enter your full name.")
  .max(80, "Please keep this under 80 characters.");
const email = z.email("Please enter a valid email address.").trim().max(120);

/**
 * Honeypot: real people never see or fill this field. The name and label are
 * deliberately meaningless so browser autofill leaves it alone.
 */
export const HONEYPOT_FIELD = "jr_hp";
const honeypot = z.string().optional();

export const contactSchema = z.object({
  name,
  email,
  message: z
    .string()
    .trim()
    .min(10, "Tell us a little more (at least 10 characters).")
    .max(2000, "Please keep your message under 2000 characters."),
  [HONEYPOT_FIELD]: honeypot,
});

export const subscribeSchema = z.object({
  email,
  [HONEYPOT_FIELD]: honeypot,
});

export const talentRequestSchema = z.object({
  company: z.string().trim().min(2, "Please enter your company name.").max(120),
  contactName: name,
  email,
  role: z.string().trim().min(2, "Which role do you need to fill?").max(120),
  headcount: z.coerce
    .number({ error: "Enter a number of people." })
    .int("Enter a whole number.")
    .min(1, "At least 1 person.")
    .max(500, "For more than 500 people, tell us in the message."),
  message: z.string().trim().max(2000, "Please keep this under 2000 characters.").optional(),
  [HONEYPOT_FIELD]: honeypot,
});

export const SPONSOR_INTERESTS = [
  "Advertise on the website",
  "Sponsor a programme",
  "Advertising plus employee memberships",
  "Not sure yet",
] as const;

export const SPONSOR_BUDGETS = [
  "Prefer to discuss",
  "Under $1,000",
  "$1,000 to $10,000",
  "$10,000 to $50,000",
  "Over $50,000",
] as const;

export const sponsorSchema = z.object({
  company: z.string().trim().min(2, "Please enter your company name.").max(120),
  contactName: name,
  email,
  interest: z.enum(SPONSOR_INTERESTS, { error: "Choose what you are interested in." }),
  budget: z.enum(SPONSOR_BUDGETS).optional(),
  message: z.string().trim().max(2000, "Please keep this under 2000 characters.").optional(),
  [HONEYPOT_FIELD]: honeypot,
});

export const STARTUP_STAGES = [
  "Just an idea",
  "Getting started",
  "Already trading",
] as const;

export const STARTUP_NEEDS = [
  "Registering and setting up",
  "A business plan",
  "Funding and grants",
  "Finding staff",
  "Branding and a website",
  "Not sure yet",
] as const;

export const startupSchema = z.object({
  name,
  email,
  business: z.string().trim().max(120, "Please keep this under 120 characters.").optional(),
  stage: z.enum(STARTUP_STAGES, { error: "Choose where you are now." }),
  need: z.enum(STARTUP_NEEDS, { error: "Choose what you need help with." }),
  message: z.string().trim().max(2000, "Please keep this under 2000 characters.").optional(),
  [HONEYPOT_FIELD]: honeypot,
});

export const applySchema = z.object({
  jobId: z.string().min(1),
  name,
  email,
  phone: z
    .string()
    .trim()
    .regex(/^\+?[\d\s().-]{7,20}$/, "Please enter a valid phone number."),
  coverNote: z.string().trim().max(1500, "Please keep your note under 1500 characters.").optional(),
  consent: z.literal("on", { error: "Please confirm we can share your details with the employer." }),
  [HONEYPOT_FIELD]: honeypot,
});

export const CV_MAX_BYTES = 5 * 1024 * 1024;
const CV_TYPES: Record<string, string> = {
  pdf: "application/pdf",
  docx: "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
};
export const CV_ACCEPT = ".pdf,.docx," + Object.values(CV_TYPES).join(",");

/** Returns an error message, or null when the file is an acceptable CV. */
export function validateCv(file: File | null | undefined): string | null {
  if (!file || file.size === 0) return "Please attach your resume.";
  const ext = file.name.split(".").pop()?.toLowerCase() ?? "";
  const expected = CV_TYPES[ext];
  if (!expected || (file.type && file.type !== expected)) {
    return "Your resume must be a PDF or DOCX file.";
  }
  if (file.size > CV_MAX_BYTES) return "Your resume must be 5 MB or smaller.";
  return null;
}

export type FieldErrors = Record<string, string | undefined>;

export function toFieldErrors(error: z.ZodError): FieldErrors {
  const out: FieldErrors = {};
  for (const issue of error.issues) {
    const key = String(issue.path[0] ?? "form");
    out[key] ??= issue.message;
  }
  return out;
}
