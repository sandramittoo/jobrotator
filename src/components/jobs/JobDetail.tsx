"use client";

import { ArrowUpRight, Check, Link2, Users } from "lucide-react";
import Link from "next/link";
import { useState, ViewTransition } from "react";
import { Button } from "@/components/ui/Button";
import { isSampleJob, jobs, type Category, type Job } from "@/data/jobs";
import { formatDate, formatSalary } from "@/lib/format";
import { ordinal } from "@/lib/platform/format";
import { CategoryIcon } from "./CategoryIcon";
import { SaveButton } from "./SaveButton";
import { usePlaces } from "./usePlaces";

type Props = {
  job: Job;
  saved: boolean;
  onToggleSave: () => void;
  onApply: () => void;
  hrefFor: (id: string) => string;
};

// Categories close enough to suggest when a category has few roles of its own.
const RELATED: Partial<Record<Category, Category[]>> = {
  Finance: ["Administrative"],
  Administrative: ["Finance", "Customer Service"],
  "Customer Service": ["Hospitality", "Administrative"],
  Hospitality: ["Culinary", "Customer Service"],
  Culinary: ["Hospitality"],
  Construction: [],
};

/**
 * Up to three genuinely similar roles: same category first, then the same
 * employer, then a closely related category. Never padded with unrelated
 * roles just to fill a slot.
 */
function similarRoles(job: Job) {
  const others = jobs.filter((j) => j.id !== job.id);
  const picks: Job[] = [];
  const add = (list: Job[]) => list.forEach((j) => picks.length < 3 && !picks.includes(j) && picks.push(j));
  add(others.filter((j) => j.category === job.category));
  add(others.filter((j) => j.company === job.company));
  add(others.filter((j) => RELATED[job.category]?.includes(j.category)));
  return picks;
}

export function JobDetail({ job, saved, onToggleSave, onApply, hrefFor }: Props) {
  const similar = similarRoles(job);
  const line = usePlaces().get(job.id);
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const copied = copiedId === job.id;

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(`${window.location.origin}/jobs?id=${job.id}`);
      setCopiedId(job.id);
      setTimeout(() => setCopiedId(null), 2000);
    } catch {
      // Clipboard can be blocked; the URL bar already holds the same link.
    }
  }

  const facts = [
    { label: "Location", value: `${job.location} · ${job.workplace}` },
    { label: "Job type", value: job.type },
    { label: "Pay", value: formatSalary(job.salary) ?? "Discussed at interview" },
    { label: "Posted", value: formatDate(job.posted) },
  ];

  return (
    <article key={job.id} className="animate-rise p-6 sm:p-8" aria-labelledby={`job-title-${job.id}`}>
      <div className="flex flex-wrap items-center gap-2">
        <span className="inline-flex items-center gap-1.5 rounded-full bg-surface px-3 py-1 text-xs font-medium text-fg">
          <CategoryIcon category={job.category} className="size-3.5" />
          {job.category}
        </span>
        {isSampleJob(job.id) && (
          <span className="rounded-full border border-line px-3 py-1 text-xs font-medium text-ink-soft">
            Sample listing
          </span>
        )}
      </div>

      <ViewTransition name={`job-title-${job.id}`} share="morph" default="none">
        <h2
          id={`job-title-${job.id}`}
          className="mt-5 font-display text-[clamp(1.75rem,3vw,2.35rem)] leading-[1.08] font-bold tracking-[-0.03em] text-balance"
        >
          {job.title}
        </h2>
      </ViewTransition>
      <p className="mt-1.5 text-ink-soft">{job.company}</p>

      <dl className="mt-6 grid grid-cols-2 gap-px overflow-hidden rounded-xl border border-line bg-line">
        {facts.map((f) => (
          <div key={f.label} className="bg-surface p-4">
            <dt className="text-xs font-semibold text-mute">{f.label}</dt>
            <dd className="mt-1 text-sm font-semibold text-fg">{f.value}</dd>
          </div>
        ))}
      </dl>

      {line && (
        <p className="mt-6 flex items-start gap-3 rounded-xl bg-ink p-4 text-paper">
          <Users aria-hidden className="mt-0.5 size-5 shrink-0" />
          <span>
            <strong className="font-semibold">
              You are {ordinal(line.place)} of {line.of} in line for this role.
            </strong>{" "}
            {line.inReview
              ? "The company is choosing its rotation group."
              : line.state === "offered"
                ? "It is yours to accept now."
                : "We email you when it is your turn."}
          </span>
        </p>
      )}

      <div className="mt-6 flex flex-wrap gap-2">
        {/* Nobody applies to a line they are already in. */}
        <Button size="md" onClick={line ? undefined : onApply} href={line ? "/account" : undefined} className="flex-1 sm:flex-none">
          {line ? "See your lines" : "Apply now"}
          <ArrowUpRight aria-hidden className="size-4" />
        </Button>
        <SaveButton saved={saved} onToggle={onToggleSave} title={job.title} withLabel />
        <button
          type="button"
          onClick={copyLink}
          className="inline-flex h-11 items-center gap-2 rounded-xl border border-line bg-paper px-4 text-base font-medium text-ink-soft transition-colors hover:border-ink hover:text-fg"
        >
          {copied ? <Check aria-hidden className="size-4" /> : <Link2 aria-hidden className="size-4" />}
          <span aria-live="polite">{copied ? "Link copied" : "Copy link"}</span>
        </button>
      </div>

      <div className="mt-10 space-y-8 border-t border-line pt-8">
        <section>
          <h3 className="font-display text-lg font-bold tracking-[-0.03em]">About the role</h3>
          <p className="mt-2 leading-relaxed text-ink-soft">{job.summary}</p>
        </section>
        <DetailList title="What you will do" items={job.responsibilities} />
        <DetailList title="What you will bring" items={job.requirements} />
      </div>

      {similar.length > 0 && (
        <section className="mt-10 border-t border-line pt-8" aria-labelledby={`similar-${job.id}`}>
          <h3 id={`similar-${job.id}`} className="font-display text-lg font-bold tracking-[-0.03em]">
            Similar roles
          </h3>
          <ul className="mt-3 flex flex-col gap-2">
            {similar.map((s) => (
              <li key={s.id}>
                <Link
                  href={hrefFor(s.id)}
                  replace
                  scroll={false}
                  className="group flex items-center gap-3 rounded-xl bg-surface p-3 pr-4 transition-colors hover:bg-tint"
                >
                  <span className="grid size-9 shrink-0 place-items-center rounded-full bg-paper">
                    <CategoryIcon category={s.category} className="size-4" />
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-medium">{s.title}</span>
                    <span className="block truncate text-xs text-ink-soft">
                      {s.company} · {s.location}
                    </span>
                  </span>
                  <ArrowUpRight aria-hidden className="size-4 shrink-0" />
                </Link>
              </li>
            ))}
          </ul>
        </section>
      )}
    </article>
  );
}

function DetailList({ title, items }: { title: string; items: string[] }) {
  if (items.length === 0) return null;
  return (
    <section>
      <h3 className="font-display text-lg font-bold tracking-[-0.03em]">{title}</h3>
      <ul className="mt-3 space-y-2.5">
        {items.map((item) => (
          <li key={item} className="flex gap-3 leading-relaxed text-ink-soft">
            <span aria-hidden className="mt-[0.6rem] size-1.5 shrink-0 rounded-full bg-ink" />
            {item}
          </li>
        ))}
      </ul>
    </section>
  );
}
