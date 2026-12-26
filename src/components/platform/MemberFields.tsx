"use client";

import { BadgeCheck, FileCheck2, GraduationCap, IdCard, Lock, Plus, Upload, X } from "lucide-react";
import { useId, useRef, useState } from "react";
import { Checkbox, Input, Select, Textarea } from "@/components/ui/fields";
import { CATEGORIES, LOCATIONS, type Category, type Location } from "@/data/jobs";
import { cn } from "@/lib/format";
import { MEMBERSHIPS, MEMBERSHIP_FEATURES } from "@/lib/platform/membership";
import {
  COMMON_CERTIFICATES,
  CREDENTIAL_KINDS,
  CREDENTIAL_KIND_LABELS,
  type Credential,
  type CredentialKind,
  GROUPS,
  GROUP_LABELS,
  WORK_KINDS,
  WORK_KIND_LABELS,
  type Group,
  type Member,
  type MembershipId,
  type WorkKind,
} from "@/lib/platform/types";
import { ChoiceCards } from "./choices";
import { useFieldNiches } from "./useFieldNiches";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";

/** A member profile while it is being edited: years are strings until saved. */
export type MemberDraft = Omit<
  Member,
  | "id"
  | "status"
  | "joined"
  | "lastPlaced"
  | "placements"
  | "skills"
  | "location"
  | "agreement"
  | "phoneVerifiedAt"
> & {
  location: Location | "";
  skills: { field: Category | ""; title: string; years: string }[];
};

type SectionProps = {
  value: MemberDraft;
  onChange: (patch: Partial<MemberDraft>) => void;
  errors: Record<string, string>;
  /**
   * Called with the file itself when proof is picked (or null when removed),
   * for screens that upload it. The draft keeps only the file's details.
   */
  onProofFile?: (credentialId: string, file: File | null) => void;
};

export function emptyDraft(): MemberDraft {
  return {
    name: "",
    email: "",
    phone: "",
    location: "",
    anyLocation: false,
    headline: "",
    about: "",
    skills: [{ field: "", title: "", years: "" }],
    credentials: [],
    referredBy: "",
    kinds: ["cover", "temporary"],
    hours: "either",
    // Empty means "from today"; filled in when the form is submitted.
    availableFrom: "",
    groups: [],
    plan: "standard",
  };
}

export function draftFromMember(m: Omit<Member, "placements">): MemberDraft {
  return { ...m, skills: m.skills.map((s) => ({ ...s, years: String(s.years) })) };
}

/** The draft in the shape the schemas and store expect. */
export function draftToInput(d: MemberDraft) {
  return {
    ...d,
    availableFrom: d.availableFrom || new Date().toLocaleDateString("en-CA"),
    location: d.location || undefined,
    skills: d.skills.map((s) => ({ field: s.field || undefined, title: s.title, years: s.years === "" ? undefined : Number(s.years) })),
  };
}

export function BasicsSection({
  value,
  onChange,
  errors,
  lockEmail = false,
  phoneRequired = false,
  phoneHint = PHONE_CHECK ? "We text a code to confirm it. Each number can be on one account." : "Companies see it only after you say yes to an offer.",
}: SectionProps & {
  /** The email came from the sign in (Clerk) and cannot be changed here. */
  lockEmail?: boolean;
  /** The API needs a phone number, so with Clerk it is not optional. */
  phoneRequired?: boolean;
  phoneHint?: string;
}) {
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <div data-field="name">
        <Input label="Full name" autoComplete="name" value={value.name} onChange={(e) => onChange({ name: e.target.value })} error={errors.name} />
      </div>
      <div data-field="email">
        <Input
          label="Email"
          type="email"
          autoComplete="email"
          value={value.email}
          readOnly={lockEmail}
          onChange={(e) => onChange({ email: e.target.value })}
          error={errors.email}
        />
      </div>
      <div data-field="phone">
        <Input
          label="Phone"
          optional={!phoneRequired}
          type="tel"
          autoComplete="tel"
          value={value.phone}
          onChange={(e) => onChange({ phone: e.target.value })}
          hint={phoneHint}
          error={errors.phone}
        />
      </div>
      <div data-field="location">
        <Select
          label="Where do you live?"
          value={value.location}
          onChange={(e) => onChange({ location: e.target.value as Location })}
          error={errors.location}
          options={[{ value: "", label: "Choose a city" }, ...LOCATIONS.map((l) => ({ value: l, label: l }))]}
        />
      </div>
      <Checkbox
        className="sm:col-span-2"
        label="I can travel to work in other cities too"
        checked={value.anyLocation}
        onChange={(e) => onChange({ anyLocation: e.target.checked })}
      />
      <Input
        fieldClassName="sm:col-span-2"
        label="Who referred you?"
        optional
        hint="A social worker, school placement office, friend or organisation. It helps us thank them."
        value={value.referredBy}
        onChange={(e) => onChange({ referredBy: e.target.value })}
      />
      <Input
        fieldClassName="sm:col-span-2"
        label="Headline"
        optional
        placeholder="Line cook who is great with guests"
        value={value.headline}
        onChange={(e) => onChange({ headline: e.target.value })}
      />
      <Textarea
        fieldClassName="sm:col-span-2"
        label="About you"
        optional
        placeholder="What you have done, what you enjoy and what you are great at."
        value={value.about}
        onChange={(e) => onChange({ about: e.target.value })}
      />
    </div>
  );
}

const SKILL_NAMES = ["Primary skill", "Second skill", "Third skill"];
const SKILL_HINTS = [
  "What you are best at. You are offered these roles first.",
  "If there is nothing in your primary field, you are offered these next.",
  "One more door that can open for you.",
];

export function SkillsSection({ value, onChange, errors }: SectionProps) {
  const skills = value.skills;
  const setSkill = (i: number, patch: Partial<MemberDraft["skills"][number]>) =>
    onChange({ skills: skills.map((s, j) => (j === i ? { ...s, ...patch } : s)) });

  return (
    <div className="flex flex-col gap-4">
      {skills.map((s, i) => (
        <fieldset key={i} className="relative rounded-[0.875rem] border border-line p-4 sm:p-5">
          <legend className="sr-only">{SKILL_NAMES[i]}</legend>
          <div className="mb-4 flex items-start justify-between gap-3">
            <div className="flex items-start gap-3">
              <span
                aria-hidden
                className={cn(
                  "grid size-8 shrink-0 place-items-center rounded-full font-display text-sm font-bold",
                  i === 0 ? "bg-ink text-paper" : "bg-surface text-fg",
                )}
              >
                {i + 1}
              </span>
              <div>
                <p className="font-medium text-fg">{SKILL_NAMES[i]}</p>
                <p className="text-sm text-mute">{SKILL_HINTS[i]}</p>
              </div>
            </div>
            {i > 0 && (
              <button
                type="button"
                onClick={() => onChange({ skills: skills.filter((_, j) => j !== i) })}
                aria-label={`Remove ${SKILL_NAMES[i].toLowerCase()}`}
                className="grid size-9 shrink-0 place-items-center rounded-full text-ink-soft transition-colors hover:bg-surface hover:text-fg"
              >
                <X aria-hidden className="size-4" />
              </button>
            )}
          </div>
          <div className="grid gap-3 sm:grid-cols-[1fr_1.3fr_0.6fr]">
            <div data-field={`skills.${i}.field`}>
              <Select
                label="Field"
                value={s.field}
                // A new field has its own niches, so the old one no longer applies.
                onChange={(e) =>
                  setSkill(i, { field: e.target.value as Category, title: "" })
                }
                error={errors[`skills.${i}.field`]}
                options={[{ value: "", label: "Choose a field" }, ...CATEGORIES.map((c) => ({ value: c, label: c }))]}
              />
            </div>
            <div data-field={`skills.${i}.title`}>
              <NicheSelect
                field={s.field}
                value={s.title}
                onChange={(title) => setSkill(i, { title })}
                error={errors[`skills.${i}.title`]}
              />
            </div>
            <div data-field={`skills.${i}.years`}>
              <Input
                label="Years"
                type="number"
                min={0}
                max={60}
                inputMode="numeric"
                value={s.years}
                hint="0 is fine"
                onChange={(e) => setSkill(i, { years: e.target.value })}
                error={errors[`skills.${i}.years`]}
              />
            </div>
          </div>
        </fieldset>
      ))}
      {errors.skills && (
        <p className="text-sm font-medium text-danger">{errors.skills}</p>
      )}
      {skills.length < 3 && (
        <button
          type="button"
          onClick={() => onChange({ skills: [...skills, { field: "", title: "", years: "" }] })}
          className="flex items-center justify-center gap-2 rounded-[0.875rem] border border-dashed border-line-strong px-4 py-4 font-medium text-fg transition-colors hover:border-ink hover:bg-surface"
        >
          <Plus aria-hidden className="size-4" />
          Add a {skills.length === 1 ? "second" : "third"} skill
        </button>
      )}
    </div>
  );
}

/**
 * What they do, picked from the field's niches so roles for that niche reach
 * them. A title written before niches existed stays selectable, marked so the
 * member picks from the list next time.
 */
function NicheSelect({
  field,
  value,
  onChange,
  error,
}: {
  field: Category | "";
  value: string;
  onChange: (title: string) => void;
  error?: string;
}) {
  const niches = useFieldNiches(field || "Tech");
  if (!field) {
    return (
      <Select
        label="What you do"
        value=""
        onChange={() => {}}
        disabled
        options={[{ value: "", label: "Choose a field first" }]}
      />
    );
  }
  const legacy =
    value && !niches.includes(value)
      ? [{ value, label: `${value} (pick from the list)` }]
      : [];
  return (
    <Select
      label="What you do"
      value={value}
      onChange={(e) => onChange(e.target.value)}
      error={error}
      hint={
        legacy.length
          ? "Pick the closest match so the right roles reach you."
          : undefined
      }
      options={[
        { value: "", label: "Choose what you do" },
        ...legacy,
        ...niches.map((n) => ({ value: n, label: n })),
      ]}
    />
  );
}

export function AvailabilitySection({ value, onChange, errors }: SectionProps) {
  return (
    <div className="flex flex-col gap-6">
      <div data-field="kinds">
        <ChoiceCards
          legend="What kind of work are you open to?"
          hint="Choose all that apply. Cover and temporary work is the fastest way to build experience."
          multiple
          choices={WORK_KINDS.map((k) => ({ value: k, label: WORK_KIND_LABELS[k].label, hint: WORK_KIND_LABELS[k].hint }))}
          value={value.kinds}
          onChange={(v) => onChange({ kinds: v as WorkKind[] })}
          error={errors.kinds}
        />
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <Select
          label="Hours"
          value={value.hours}
          onChange={(e) => onChange({ hours: e.target.value as MemberDraft["hours"] })}
          options={[
            { value: "either", label: "Full-time or part-time" },
            { value: "full", label: "Full-time only" },
            { value: "part", label: "Part-time only" },
          ]}
        />
        <div data-field="availableFrom">
          <Input
            label="Available from"
            hint="Leave empty if you can start now."
            type="date"
            value={value.availableFrom}
            onChange={(e) => onChange({ availableFrom: e.target.value })}
            error={errors.availableFrom}
          />
        </div>
      </div>
      <div>
        <ChoiceCards
          legend="Anything you would like us to know?"
          hint="Optional and private. It helps us point you to the right programmes. Employers never see it and it never changes your place in line."
          multiple
          choices={GROUPS.map((g) => ({ value: g, label: GROUP_LABELS[g] }))}
          value={value.groups}
          onChange={(v) => onChange({ groups: v as Group[] })}
        />
        <p className="mt-2 flex items-center gap-1.5 text-sm text-mute">
          <Lock aria-hidden className="size-3.5" />
          Private to you and the Job Rotator team.
        </p>
      </div>
    </div>
  );
}

/** `current` marks the plan they are on already, when they are changing it. */
export function PlanSection({
  value,
  onChange,
  errors,
  current,
  currentLabel = "Active",
}: SectionProps & { current?: MembershipId; currentLabel?: string }) {
  return (
    <div className="flex flex-col gap-5">
      <fieldset>
        <legend className="sr-only">Membership</legend>
        <div className="grid gap-3 sm:grid-cols-2">
          {MEMBERSHIPS.map((m) => {
            const on = value.plan === m.id;
            return (
              <label
                key={m.id}
                className={cn(
                  "flex cursor-pointer flex-col gap-1 rounded-[0.875rem] border p-5 transition-colors has-[:focus-visible]:ring-4 has-[:focus-visible]:ring-ink/10",
                  on ? "border-ink bg-ink text-paper" : "border-line hover:border-line-strong",
                )}
              >
                <input
                  type="radio"
                  name="plan"
                  value={m.id}
                  checked={on}
                  onChange={() => onChange({ plan: m.id as MembershipId })}
                  className="sr-only"
                />
                <span className="flex items-baseline justify-between gap-3">
                  <span className="flex items-center gap-2 font-display text-xl font-bold tracking-[-0.03em]">
                    {m.name}
                    {current === m.id && (
                      <span className="rounded-full bg-[#e6f4ec] px-2.5 py-0.5 font-sans text-xs font-medium tracking-normal text-success">{currentLabel}</span>
                    )}
                  </span>
                  <span className="font-display text-xl font-bold tabular-nums">
                    {m.price === 0 ? "Free" : `$${m.price}`}
                    {m.price > 0 && (
                      <span
                        className={cn(
                          "text-sm font-normal",
                          on ? "text-white/75" : "text-mute",
                        )}
                      >
                        {" "}
                        /month
                      </span>
                    )}
                  </span>
                </span>
                <span className={cn("text-sm", on ? "text-white/80" : "text-ink-soft")}>{m.who}</span>
              </label>
            );
          })}
        </div>
      </fieldset>
      {errors.plan && (
        <p className="text-sm font-medium text-danger">{errors.plan}</p>
      )}
      <div className="rounded-[0.875rem] bg-surface p-5">
        <p className="font-medium text-fg">Every plan includes</p>
        <ul className="mt-2 grid gap-1.5 text-sm text-ink-soft sm:grid-cols-2">
          {MEMBERSHIP_FEATURES.map((f) => (
            <li key={f} className="flex items-start gap-2">
              <span aria-hidden className="mt-2 size-1.5 shrink-0 rounded-full bg-accent" />
              {f}
            </li>
          ))}
        </ul>
        <p className="mt-3 text-sm text-mute">
          Sample prices in CAD. Paying more never moves anyone up the line.
        </p>
      </div>
    </div>
  );
}

const KIND_ICONS: Record<CredentialKind, typeof GraduationCap> = {
  degree: GraduationCap,
  diploma: GraduationCap,
  certificate: BadgeCheck,
  licence: IdCard,
};

function newCredential(kind: CredentialKind, name = ""): Credential {
  return {
    id: `c-${Math.random().toString(36).slice(2, 9)}`,
    kind,
    name,
    issuer: "",
    year: "",
    expires: null,
    verified: false,
    proof: null,
  };
}

/**
 * Degrees, diplomas, certificates and licences. Many roles need a
 * certificate, such as Food Handler or Working at Heights, so the common
 * ones are one tap to add and use the same names employers pick.
 */
export function CredentialsSection({ value, onChange, errors, onProofFile }: SectionProps) {
  const list = value.credentials;
  const set = (id: string, patch: Partial<Credential>) =>
    onChange({
      credentials: list.map((c) =>
        c.id === id ? { ...c, ...patch, verified: false } : c,
      ),
    });
  const held = new Set(list.map((c) => c.name.toLowerCase()));
  const quick = COMMON_CERTIFICATES.filter((c) => !held.has(c.toLowerCase())).slice(0, 8);

  return (
    <div className="flex flex-col gap-4">
      <datalist id="common-certificates">
        {COMMON_CERTIFICATES.map((c) => (
          <option key={c} value={c} />
        ))}
      </datalist>

      {list.length === 0 && (
        <p className="rounded-[0.875rem] bg-surface px-4 py-4 text-ink-soft">
          No degrees or certificates yet. That is fine: plenty of roles need neither. Add any you have
          and they open more doors.
        </p>
      )}

      {list.map((c, i) => {
        const Icon = KIND_ICONS[c.kind];
        const renewable = c.kind === "certificate" || c.kind === "licence";
        return (
          <fieldset key={c.id} className="rounded-[0.875rem] border border-line p-4 sm:p-5">
            <legend className="sr-only">{c.name || CREDENTIAL_KIND_LABELS[c.kind]}</legend>
            <div className="mb-4 flex items-center justify-between gap-3">
              <span className="flex items-center gap-2.5 font-medium text-fg">
                <span className="grid size-9 place-items-center rounded-full bg-surface text-ink">
                  <Icon aria-hidden className="size-4" />
                </span>
                {c.name || `New ${CREDENTIAL_KIND_LABELS[c.kind].toLowerCase()}`}
              </span>
              <button
                type="button"
                onClick={() => onChange({ credentials: list.filter((x) => x.id !== c.id) })}
                aria-label={`Remove ${c.name || CREDENTIAL_KIND_LABELS[c.kind].toLowerCase()}`}
                className="grid size-9 shrink-0 place-items-center rounded-full text-ink-soft transition-colors hover:bg-surface hover:text-fg"
              >
                <X aria-hidden className="size-4" />
              </button>
            </div>
            <div className="grid gap-3 sm:grid-cols-2">
              <Select
                label="Type"
                value={c.kind}
                onChange={(e) => set(c.id, { kind: e.target.value as CredentialKind })}
                options={CREDENTIAL_KINDS.map((k) => ({ value: k, label: CREDENTIAL_KIND_LABELS[k] }))}
              />
              <div data-field={`credentials.${i}.name`}>
                <Input
                  label="Name"
                  list={renewable ? "common-certificates" : undefined}
                  placeholder={renewable ? "Food Handler Certificate" : "Bachelor of Commerce"}
                  value={c.name}
                  onChange={(e) => set(c.id, { name: e.target.value })}
                  error={errors[`credentials.${i}.name`]}
                />
              </div>
              <Input
                label={renewable ? "Issued by" : "School or college"}
                optional
                value={c.issuer}
                onChange={(e) => set(c.id, { issuer: e.target.value })}
              />
              <div className="grid grid-cols-2 gap-3">
                <div data-field={`credentials.${i}.year`}>
                  <Input
                    label="Year"
                    optional
                    inputMode="numeric"
                    maxLength={4}
                    placeholder="2021"
                    value={c.year}
                    onChange={(e) => set(c.id, { year: e.target.value })}
                    error={errors[`credentials.${i}.year`]}
                  />
                </div>
                {renewable && (
                  <Input
                    label="Expires"
                    optional
                    type="date"
                    value={c.expires ?? ""}
                    onChange={(e) => set(c.id, { expires: e.target.value || null })}
                  />
                )}
              </div>
            </div>
            <ProofUpload
              credential={c}
              onChange={(proof, file) => {
                set(c.id, { proof });
                onProofFile?.(c.id, file);
              }}
            />
          </fieldset>
        );
      })}

      <div className="grid gap-2 sm:grid-cols-2">
        <button
          type="button"
          onClick={() => onChange({ credentials: [...list, newCredential("degree")] })}
          className="flex items-center justify-center gap-2 rounded-[0.875rem] border border-dashed border-line-strong px-4 py-4 font-medium text-ink transition-colors hover:border-ink hover:bg-surface"
        >
          <GraduationCap aria-hidden className="size-4" />
          Add a degree or diploma
        </button>
        <button
          type="button"
          onClick={() => onChange({ credentials: [...list, newCredential("certificate")] })}
          className="flex items-center justify-center gap-2 rounded-[0.875rem] border border-dashed border-line-strong px-4 py-4 font-medium text-ink transition-colors hover:border-ink hover:bg-surface"
        >
          <BadgeCheck aria-hidden className="size-4" />
          Add a certificate or licence
        </button>
      </div>

      {quick.length > 0 && (
        <div>
          <p className="text-sm font-medium text-ink-soft">Common certificates, one tap to add</p>
          <ul className="mt-2 flex flex-wrap gap-2">
            {quick.map((name) => (
              <li key={name}>
                <button
                  type="button"
                  onClick={() =>
                    onChange({
                      credentials: [...list, newCredential(name.toLowerCase().includes("licence") ? "licence" : "certificate", name)],
                    })
                  }
                  className="inline-flex h-9 items-center gap-1.5 rounded-xl border border-line px-3.5 text-sm font-medium text-fg transition-colors hover:border-ink hover:text-ink"
                >
                  <Plus aria-hidden className="size-3.5" />
                  {name}
                </button>
              </li>
            ))}
          </ul>
        </div>
      )}
      <p className="text-sm text-mute">
        The Job Rotator team checks certificates before your first placement. Checked ones show a tick.
      </p>
    </div>
  );
}

const PROOF_TYPES = ["application/pdf", "image/jpeg", "image/png"];
const PROOF_MAX = 5 * 1024 * 1024;

function fileSize(bytes: number) {
  return bytes < 1024 * 1024 ? `${Math.round(bytes / 1024)} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

/**
 * Upload proof of a degree or certificate: a PDF or a photo, up to 5 MB.
 * The demo keeps the file's details; the backend will store the file itself
 * for the Job Rotator team to check.
 */
function ProofUpload({
  credential,
  onChange,
}: {
  credential: Credential;
  onChange: (proof: Credential["proof"], file: File | null) => void;
}) {
  const id = useId();
  const input = useRef<HTMLInputElement>(null);
  const [error, setError] = useState("");
  const proof = credential.proof;

  function pick(file: File | undefined) {
    if (!file) return;
    if (!PROOF_TYPES.includes(file.type)) return setError("Upload a PDF, JPG or PNG.");
    if (file.size > PROOF_MAX) return setError("That file is over 5 MB. Try a smaller scan or photo.");
    setError("");
    onChange({ name: file.name, size: file.size, type: file.type, uploadedAt: new Date().toISOString() }, file);
  }

  return (
    <div className="mt-4 border-t border-line pt-4">
      <input
        ref={input}
        id={id}
        type="file"
        accept=".pdf,image/jpeg,image/png"
        className="sr-only"
        onChange={(e) => {
          pick(e.target.files?.[0]);
          e.target.value = "";
        }}
      />
      {proof ? (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-surface px-3.5 py-3">
          <span className="flex min-w-0 items-center gap-2.5">
            <FileCheck2 aria-hidden className="size-5 shrink-0 text-success" />
            <span className="min-w-0">
              <span className="block truncate text-sm font-medium text-fg">{proof.name}</span>
              <span className="block text-xs text-mute">
                {fileSize(proof.size)} ·{" "}
                {credential.verified
                  ? "Checked by the Job Rotator team"
                  : credential.rejectedReason
                    ? `Not accepted: ${credential.rejectedReason}`
                  : "Waiting for a check"}
              </span>
            </span>
          </span>
          <span className="flex gap-1">
            <button type="button" onClick={() => input.current?.click()} className="rounded-lg px-2.5 py-1.5 text-sm font-medium text-ink hover:bg-paper">
              Replace
            </button>
            <button type="button" onClick={() => onChange(null, null)} className="rounded-lg px-2.5 py-1.5 text-sm font-medium text-ink-soft hover:bg-paper">
              Remove
            </button>
          </span>
        </div>
      ) : (
        <label
          htmlFor={id}
          className="flex cursor-pointer items-center gap-3 rounded-xl border border-dashed border-line-strong px-3.5 py-3 transition-colors hover:border-ink hover:bg-surface"
        >
          <Upload aria-hidden className="size-5 shrink-0 text-ink" />
          <span>
            <span className="block text-sm font-medium text-fg">Upload proof</span>
            <span className="block text-xs text-mute">A PDF or a clear photo of your certificate, up to 5 MB</span>
          </span>
        </label>
      )}
      {error && <p className="mt-2 text-sm font-medium text-danger">{error}</p>}
    </div>
  );
}
