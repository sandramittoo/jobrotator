/**
 * Validation for the platform forms. The same schemas will validate the
 * backend's API input, so the rules live in one place.
 */
import { z } from "zod";
import { CATEGORIES, LOCATIONS, PAY_PERIODS } from "@/data/jobs";
import { COVER_REASONS, CREDENTIAL_KINDS, GROUPS, WORK_KINDS } from "./types";
import { fullDate, secondStart } from "./turns";

const text = (max: number) => z.string().trim().max(max);
const required = (msg: string, max = 120) => z.string().trim().min(1, msg).max(max);

export const skillSchema = z.object({
  field: z.enum(CATEGORIES, { error: "Choose a field." }),
  title: required("Say what you do, for example Line cook.", 60),
  years: z
    .number({ error: "Add your years. 0 is fine." })
    .int("Use a whole number of years.")
    .min(0, "Use 0 or more.")
    .max(60, "Use 60 or less."),
});

export const memberBasicsSchema = z.object({
  name: required("Add your full name.", 80).refine((v) => v.length >= 2, "Add your full name."),
  email: z.email({ error: "Enter a valid email address." }).max(120),
  phone: text(30),
  location: z.enum(LOCATIONS, { error: "Choose where you live." }),
  anyLocation: z.boolean(),
  headline: text(100),
  about: text(800),
  referredBy: text(120),
});

export const memberSkillsSchema = z.object({
  skills: z
    .array(skillSchema)
    .min(1, "Add your primary skill.")
    .max(3)
    .refine((list) => new Set(list.map((s) => s.field)).size === list.length, {
      message: "Pick a different field for each skill.",
    }),
});

export const credentialSchema = z.object({
  id: z.string(),
  kind: z.enum(CREDENTIAL_KINDS),
  name: required("Name the degree or certificate.", 100),
  issuer: text(100),
  year: z.string().trim().regex(/^(19|20)\d{2}$|^$/, "Use a four-digit year, such as 2021."),
  expires: z.iso.date().nullable(),
  verified: z.boolean(),
  proof: z.object({ name: z.string(), size: z.number(), type: z.string(), uploadedAt: z.string() }).nullable(),
});

export const memberCredentialsSchema = z.object({
  credentials: z.array(credentialSchema).max(12, "Add up to 12."),
});

export const memberAvailabilitySchema = z.object({
  kinds: z.array(z.enum(WORK_KINDS)).min(1, "Choose at least one kind of work."),
  hours: z.enum(["full", "part", "either"]),
  availableFrom: z.iso.date({ error: "Choose a start date." }),
  groups: z.array(z.enum(GROUPS)),
});

export const memberPlanSchema = z.object({
  plan: z.enum(["student", "standard", "senior", "volunteer"], { error: "Choose a membership." }),
});

export const passwordSchema = z
  .string()
  .min(8, "Use at least 8 characters.")
  .max(100)
  .refine((v) => /[a-zA-Z]/.test(v) && /\d/.test(v), "Use at least one letter and one number.");

export const signInSchema = z.object({
  email: z.email({ error: "Enter the email you signed up with." }),
  password: z.string().min(1, "Enter your password."),
});

export const employerSchema = z.object({
  name: required("Add your company name."),
  contact: required("Add your name."),
  email: z.email({ error: "Enter a valid email address." }).max(120),
  location: z.enum(LOCATIONS, { error: "Choose a location." }),
});

export const openingSchema = z
  .object({
    employerId: required("Choose an employer."),
    title: required("Add a job title.", 100),
    field: z.enum(CATEGORIES, { error: "Choose a field." }),
    kind: z.enum(WORK_KINDS),
    coverReason: z.enum(COVER_REASONS).nullable(),
    location: z.enum(LOCATIONS, { error: "Choose a location." }),
    workplace: z.enum(["On-site", "Hybrid", "Remote"]),
    hours: z.enum(["full", "part"]),
    start: z.iso.date({ error: "Choose a start date." }),
    end: z.iso.date().nullable(),
    pay: z.object({ amount: z.number().positive("Pay must be above zero."), period: z.enum(PAY_PERIODS) }).nullable(),
    summary: required("Describe the work in a sentence or two.", 600),
    requirements: z.array(text(140)).max(8),
    requiredCredentials: z.array(text(100)).max(6),
    spots: z.number().int().min(1, "At least one person.").max(50),
    // Same rules and words as NewOpeningValidator in the API.
    rotation: z
      .object({
        groupSize: z
          .number()
          .int()
          .min(5, "Choose a group of 5 to 7 people.")
          .max(7, "Choose a group of 5 to 7 people."),
        stintWeeks: z
          .number()
          .int()
          .min(2, "Choose stints of 2 to 13 weeks.")
          .max(13, "Choose stints of 2 to 13 weeks."),
      })
      .nullable()
      .optional(),
    niche: z
      .string()
      .max(60, "Choose a niche from the list.")
      .nullable()
      .optional(),
    openToAnyone: z.boolean().optional(),
  })
  .refine((o) => !o.niche || !o.openToAnyone, {
    message: "Choose a niche or open the role to anyone, not both.",
    path: ["niche"],
  })
  .refine((o) => !o.rotation || o.spots === 1, {
    message: "A rotation role has one person on a stint at a time.",
    path: ["spots"],
  })
  .refine((o) => o.kind !== "cover" || o.coverReason !== null, {
    message: "Choose why cover is needed.",
    path: ["coverReason"],
  })
  .refine((o) => o.kind === "permanent" || o.end !== null, {
    message: "Add an end date.",
    path: ["end"],
  })
  .refine((o) => !o.end || o.end >= o.start, { message: "The end date is before the start.", path: ["end"] })
  .superRefine((o, ctx) => {
    // The last stint is cut short to fit the end date, but a role over before a second person could start is not a rotation.
    if (!o.rotation || !o.end || o.end < o.start) return;
    const second = secondStart(o.start, o.rotation.stintWeeks);
    if (o.end < second)
      ctx.addIssue({
        code: "custom",
        path: ["end"],
        message: `This ends before a second person could start. End it on or after ${fullDate(second)}, or choose a one-off line.`,
      });
  });

/** Flattens zod issues into { "skills.0.title": "message" } for the form. */
export function issues(error: z.ZodError) {
  const out: Record<string, string> = {};
  for (const issue of error.issues) {
    const key = issue.path.join(".");
    if (!out[key]) out[key] = issue.message;
  }
  return out;
}

export const buyoutSchema = z.object({
  amount: z.number({ error: "Enter an amount." }).min(0, "The amount cannot be negative.").max(1_000_000),
  message: text(500),
});
