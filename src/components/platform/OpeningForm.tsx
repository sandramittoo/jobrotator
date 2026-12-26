"use client";

import { BadgeCheck, Check, Plus, Siren } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { Checkbox, Input, Select, Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { ApiFailure } from "@/lib/apiClient";
import { CATEGORIES, LOCATIONS, PAY_PERIODS, PAY_PERIOD_LABELS, type Category, type Location, type PayPeriod } from "@/data/jobs";
import { issues, openingSchema } from "@/lib/platform/schemas";
import type { NewOpening } from "@/lib/platform/store";
import { COMMON_CERTIFICATES, COVER_REASONS, WORK_KINDS, WORK_KIND_LABELS, type CoverReason, type Employer, type WorkKind } from "@/lib/platform/types";
import { ChoiceCards } from "./choices";
import { TurnsNote } from "./TurnsNote";
import { useFieldNiches } from "./useFieldNiches";

/** Stint lengths offered in the form, in weeks (the API takes 2 to 13). */
const STINT_WEEKS = [2, 3, 4, 6, 8, 13];

type Draft = {
  employerId: string;
  title: string;
  field: Category | "";
  kind: WorkKind;
  coverReason: CoverReason | "";
  location: Location | "";
  workplace: "On-site" | "Hybrid" | "Remote";
  hours: "full" | "part";
  start: string;
  end: string;
  paid: "paid" | "volunteer";
  amount: string;
  period: PayPeriod;
  summary: string;
  requirements: string;
  requiredCredentials: string[];
  spots: string;
  /** "once": a one-off line, offered until the spots fill. "rotation": a group takes turns working stints. */
  runs: "once" | "rotation";
  groupSize: string;
  stintWeeks: string;
  /** "" matches anyone in the field. */
  niche: string;
  openToAnyone: boolean;
};

function today() {
  return new Date().toLocaleDateString("en-CA");
}

function blank(employer: Employer | null): Draft {
  return {
    employerId: employer?.id ?? "",
    title: "",
    field: "",
    kind: "cover",
    coverReason: "",
    location: employer?.location ?? "",
    workplace: "On-site",
    hours: "full",
    start: today(),
    end: "",
    paid: "paid",
    amount: "",
    period: "hour",
    summary: "",
    requirements: "",
    requiredCredentials: [],
    spots: "1",
    runs: "once",
    groupSize: "6",
    stintWeeks: "2",
    niche: "",
    openToAnyone: false,
  };
}

/**
 * Post an opening. Used by employers (their company is fixed) and by the
 * admin (who picks the employer). The "Need cover today" shortcut fills in
 * a same-day sick-day cover in one tap.
 */
export function OpeningForm({
  employer,
  employers,
  onSubmit,
  onCancel,
  coverToday: startAsCover = false,
}: {
  /** Start with the same-day sick cover preset filled in. */
  coverToday?: boolean;
  employer: Employer | null;
  /** Admin only: the employers to post for. */
  employers?: Employer[];
  /** May return a promise: while it runs the button is disabled, and if it fails its message and field errors show. */
  onSubmit: (opening: NewOpening) => void | Promise<unknown>;
  onCancel?: () => void;
}) {
  const [d, setD] = useState<Draft>(() =>
    startAsCover ? { ...blank(employer), kind: "cover", coverReason: "Sick day", end: today() } : blank(employer),
  );
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState("");
  const [busy, setBusy] = useState(false);
  const set = <K extends keyof Draft>(key: K, value: Draft[K]) => setD((prev) => ({ ...prev, [key]: value }));
  // Hooks run every time; with no field chosen yet the list is not shown.
  const niches = useFieldNiches(d.field || "Tech");

  function coverToday() {
    setD((prev) => ({ ...prev, runs: "once", kind: "cover", coverReason: "Sick day", start: today(), end: today() }));
  }

  /** A rotation is temporary work by default, one person on a stint at a time. */
  function setRuns(runs: Draft["runs"]) {
    setD((prev) =>
      runs === "rotation"
        ? { ...prev, runs, kind: prev.kind === "cover" ? "temporary" : prev.kind, coverReason: "", spots: "1" }
        : { ...prev, runs },
    );
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    const candidate = {
      employerId: d.employerId,
      title: d.title,
      field: d.field || undefined,
      kind: d.kind,
      coverReason: d.kind === "cover" ? d.coverReason || null : null,
      location: d.location || undefined,
      workplace: d.workplace,
      hours: d.hours,
      start: d.start,
      end: d.kind === "permanent" ? null : d.end || null,
      pay: d.paid === "volunteer" ? null : { amount: Number(d.amount) || 0, period: d.period },
      summary: d.summary,
      requirements: d.requirements.split("\n").map((r) => r.trim()).filter(Boolean),
      requiredCredentials: d.requiredCredentials,
      spots: d.runs === "rotation" ? 1 : Number(d.spots) || 0,
      rotation: d.runs === "rotation" ? { groupSize: Number(d.groupSize), stintWeeks: Number(d.stintWeeks) } : null,
      niche: d.openToAnyone ? null : d.niche || null,
      openToAnyone: d.openToAnyone,
    };
    const parsed = openingSchema.safeParse(candidate);
    if (!parsed.success) {
      const found = issues(parsed.error);
      setErrors(found);
      const first = Object.keys(found)[0];
      document.querySelector<HTMLElement>(`[data-field="${first}"] input, [data-field="${first}"] select, [data-field="${first}"] button, [data-field="${first}"] textarea`)?.focus();
      return;
    }
    setErrors({});
    setFailure("");
    setBusy(true);
    try {
      await onSubmit(parsed.data as NewOpening);
    } catch (err) {
      if (err instanceof ApiFailure && err.errors) setErrors(err.errors);
      setFailure(err instanceof Error ? err.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-6">
      <button
        type="button"
        onClick={coverToday}
        className="flex items-center gap-3 rounded-xl border border-accent bg-accent-soft/60 px-4 py-3 text-left transition-colors hover:bg-accent-soft"
      >
        <span className="grid size-10 shrink-0 place-items-center rounded-full bg-accent text-fg">
          <Siren aria-hidden className="size-5" />
        </span>
        <span>
          <span className="block font-medium text-fg">Need cover today?</span>
          <span className="block text-sm text-ink-soft">
            Someone called in sick. Fill in the role and we offer it to the first person in line right away.
          </span>
        </span>
      </button>

      {employers && (
        <div data-field="employerId">
          <Select
            label="Employer"
            value={d.employerId}
            onChange={(e) => set("employerId", e.target.value)}
            error={errors.employerId}
            options={[{ value: "", label: "Choose an employer" }, ...employers.map((x) => ({ value: x.id, label: x.name }))]}
          />
        </div>
      )}

      <div className="grid gap-4 sm:grid-cols-2">
        <div data-field="title">
          <Input label="Job title" value={d.title} onChange={(e) => set("title", e.target.value)} error={errors.title} placeholder="Line cook" />
        </div>
        <div data-field="field">
          <Select
            label="Field"
            value={d.field}
            onChange={(e) => setD((prev) => ({ ...prev, field: e.target.value as Category, niche: "" }))}
            error={errors.field}
            hint="We match people whose primary, second or third skill is in this field."
            options={[{ value: "", label: "Choose a field" }, ...CATEGORIES.map((c) => ({ value: c, label: c }))]}
          />
        </div>
      </div>

      <fieldset className="flex flex-col gap-3">
        <legend className="text-sm font-medium text-fg">Who it is for</legend>
        {d.field && !d.openToAnyone && (
          <div data-field="niche">
            <Select
              label="Niche"
              value={d.niche}
              onChange={(e) => set("niche", e.target.value)}
              error={errors.niche}
              hint="Pick a niche to reach only people who do that work, such as pastry rather than every cook."
              options={[{ value: "", label: `Anyone in ${d.field}` }, ...niches.map((n) => ({ value: n, label: n }))]}
            />
          </div>
        )}
        <Checkbox
          label={
            <>
              <span className="font-medium text-fg">Open to anyone: entry-level work.</span> Everyone available nearby
              matches, whatever their skills, such as stocking, cleaning or general labour.
            </>
          }
          checked={d.openToAnyone}
          onChange={(e) => setD((prev) => ({ ...prev, openToAnyone: e.target.checked, niche: "" }))}
          error={d.openToAnyone ? errors.niche : undefined}
        />
      </fieldset>

      <ChoiceCards
        legend="How it runs"
        choices={[
          { value: "once", label: "One-off line", hint: "Offered down the line until every spot has a yes" },
          { value: "rotation", label: "Rotation group", hint: "5 to 7 people take turns working paid stints" },
        ]}
        value={d.runs}
        onChange={(v) => setRuns(v as Draft["runs"])}
      />
      {d.runs === "rotation" && (
        <div className="grid gap-4 sm:grid-cols-2">
          <div data-field="rotation.groupSize">
            <Select
              label="People in the group"
              value={d.groupSize}
              onChange={(e) => set("groupSize", e.target.value)}
              error={errors["rotation.groupSize"]}
              hint="They each get a turn, in the order they have waited."
              options={[5, 6, 7].map((n) => ({ value: String(n), label: `${n} people` }))}
            />
          </div>
          <div data-field="rotation.stintWeeks">
            <Select
              label="Each stint lasts"
              value={d.stintWeeks}
              onChange={(e) => set("stintWeeks", e.target.value)}
              error={errors["rotation.stintWeeks"]}
              hint="One person at a time. The next starts the day after."
              options={STINT_WEEKS.map((n) => ({
                value: String(n),
                label: n === 13 ? "13 weeks (3 months)" : `${n} weeks`,
              }))}
            />
          </div>
        </div>
      )}

      <ChoiceCards
        legend="What kind of work is it?"
        choices={WORK_KINDS.map((k) => ({ value: k, label: WORK_KIND_LABELS[k].label, hint: WORK_KIND_LABELS[k].hint }))}
        value={d.kind}
        onChange={(v) => set("kind", v as WorkKind)}
        columns={4}
      />

      {d.kind === "cover" && (
        <div data-field="coverReason">
          <Select
            label="Why is cover needed?"
            value={d.coverReason}
            onChange={(e) => set("coverReason", e.target.value as CoverReason)}
            error={errors.coverReason}
            hint="The person stepping away keeps their job. Cover ends when they return."
            options={[{ value: "", label: "Choose a reason" }, ...COVER_REASONS.map((r) => ({ value: r, label: r }))]}
          />
        </div>
      )}

      <div className="grid gap-4 sm:grid-cols-2">
        <div data-field="start">
          <Input label="Start date" type="date" value={d.start} onChange={(e) => set("start", e.target.value)} error={errors.start} />
        </div>
        {d.kind !== "permanent" && (
          <div data-field="end">
            <Input label="End date" type="date" value={d.end} min={d.start} onChange={(e) => set("end", e.target.value)} error={errors.end} />
          </div>
        )}
        {d.runs === "rotation" && (
          <TurnsNote
            start={d.start}
            end={d.kind === "permanent" ? null : d.end}
            stintWeeks={Number(d.stintWeeks)}
            groupSize={Number(d.groupSize)}
            onEnd={(end) => {
              set("end", end);
              setErrors((all) => ({ ...all, end: "" }));
            }}
          />
        )}
        <div data-field="location">
          <Select
            label="Location"
            value={d.location}
            onChange={(e) => set("location", e.target.value as Location)}
            error={errors.location}
            options={[{ value: "", label: "Choose a location" }, ...LOCATIONS.map((l) => ({ value: l, label: l }))]}
          />
        </div>
        <Select
          label="Workplace"
          value={d.workplace}
          onChange={(e) => set("workplace", e.target.value as Draft["workplace"])}
          options={["On-site", "Hybrid", "Remote"].map((w) => ({ value: w, label: w }))}
        />
        <Select
          label="Hours"
          value={d.hours}
          onChange={(e) => set("hours", e.target.value as Draft["hours"])}
          options={[
            { value: "full", label: "Full-time hours" },
            { value: "part", label: "Part-time hours" },
          ]}
        />
        {d.runs === "once" ? (
          <div data-field="spots">
            <Input label="How many people?" type="number" min={1} max={50} inputMode="numeric" value={d.spots} onChange={(e) => set("spots", e.target.value)} error={errors.spots} />
          </div>
        ) : (
          errors.spots && (
            <div data-field="spots">
              <FormMessage status="error" message={errors.spots} />
            </div>
          )
        )}
      </div>

      <ChoiceCards
        legend="Pay"
        choices={[
          { value: "paid", label: "Paid", hint: "Hourly or yearly pay" },
          { value: "volunteer", label: "Volunteer", hint: "Unpaid, offered only to volunteers" },
        ]}
        value={d.paid}
        onChange={(v) => set("paid", v as Draft["paid"])}
      />
      {d.paid === "paid" && (
        <div className="grid gap-4 sm:grid-cols-2">
          <div data-field="pay.amount">
            <Input
              label={d.period === "placement" ? "Total for the placement (CAD)" : `Pay ${PAY_PERIOD_LABELS[d.period].unit.replace(/^an? /, "per ")} (CAD)`}
              type="number"
              min={0}
              inputMode="decimal"
              value={d.amount}
              onChange={(e) => set("amount", e.target.value)}
              error={errors["pay.amount"]}
            />
          </div>
          <Select
            label="Paid by"
            value={d.period}
            onChange={(e) => set("period", e.target.value as Draft["period"])}
            options={PAY_PERIODS.map((p) => ({ value: p, label: PAY_PERIOD_LABELS[p].option }))}
          />
        </div>
      )}

      <div data-field="summary">
        <Textarea
          label="About the work"
          value={d.summary}
          onChange={(e) => set("summary", e.target.value)}
          error={errors.summary}
          placeholder="Cover our breakfast line for two weeks while our cook is on vacation."
        />
      </div>
      <RequiredCredentials value={d.requiredCredentials} onChange={(v) => set("requiredCredentials", v)} />

      <Textarea
        label="Other requirements"
        optional
        hint="One per line, such as Food handler certificate."
        value={d.requirements}
        onChange={(e) => set("requirements", e.target.value)}
        rows={3}
      />

      {failure && <FormMessage status="error" message={failure} />}

      <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
        {onCancel && (
          <Button variant="outline" size="lg" onClick={onCancel}>
            Cancel
          </Button>
        )}
        <Button type="submit" size="lg" busy={busy}>
          {busy ? "Posting..." : d.runs === "rotation" ? "Post and start the group" : "Post and start the rotation"}
        </Button>
      </div>
    </form>
  );
}

/**
 * Certificates someone must hold to be offered the role. Only members who
 * hold them, and whose certificate is still valid on the start date, join
 * the line.
 */
function RequiredCredentials({ value, onChange }: { value: string[]; onChange: (v: string[]) => void }) {
  const [custom, setCustom] = useState("");
  const options = [...COMMON_CERTIFICATES, ...value.filter((v) => !(COMMON_CERTIFICATES as readonly string[]).includes(v))];
  const toggle = (name: string) => onChange(value.includes(name) ? value.filter((v) => v !== name) : [...value, name]);
  function addCustom() {
    const name = custom.trim();
    if (name && !value.includes(name)) onChange([...value, name]);
    setCustom("");
  }
  return (
    <fieldset>
      <legend className="flex items-center gap-2 text-sm font-medium text-fg">
        <BadgeCheck aria-hidden className="size-4 text-ink" />
        Required certificates <span className="font-normal text-mute">(optional)</span>
      </legend>
      <p className="mt-1 text-sm text-mute">
        Only people who hold these, valid on the start date, join the line. Leave empty if none are needed.
      </p>
      <ul className="mt-3 flex flex-wrap gap-2">
        {options.map((name) => {
          const on = value.includes(name);
          return (
            <li key={name}>
              <button
                type="button"
                aria-pressed={on}
                onClick={() => toggle(name)}
                className={
                  on
                    ? "inline-flex h-9 items-center gap-1.5 rounded-xl border border-ink bg-ink px-3.5 text-sm font-medium text-paper"
                    : "inline-flex h-9 items-center gap-1.5 rounded-xl border border-line px-3.5 text-sm font-medium text-fg transition-colors hover:border-ink"
                }
              >
                {on ? <Check aria-hidden className="size-3.5" /> : <Plus aria-hidden className="size-3.5" />}
                {name}
              </button>
            </li>
          );
        })}
      </ul>
      <div className="mt-3 flex gap-2">
        <label className="sr-only" htmlFor="custom-certificate">
          Another certificate
        </label>
        <input
          id="custom-certificate"
          value={custom}
          onChange={(e) => setCustom(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              addCustom();
            }
          }}
          placeholder="Another certificate or licence"
          className="h-11 min-w-0 flex-1 rounded-xl border border-line bg-paper px-4 text-base text-fg placeholder:text-mute hover:border-line-strong focus-visible:border-ink focus-visible:ring-4 focus-visible:ring-ink/10 focus-visible:outline-none"
        />
        <Button variant="outline" onClick={addCustom} disabled={!custom.trim()}>
          Add
        </Button>
      </div>
    </fieldset>
  );
}
