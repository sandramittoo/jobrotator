"use client";

import { MapPin, Star } from "lucide-react";
import Link from "next/link";
import { Fragment } from "react";
import { SponsoredCard } from "@/components/partners/SponsoredCard";
import type { Job } from "@/data/jobs";
import { cn, formatDate, formatSalary } from "@/lib/format";
import { CategoryIcon } from "./CategoryIcon";
import { SaveButton } from "./SaveButton";

type Props = {
  jobs: Job[];
  selectedId: string | null;
  saved: Set<string>;
  onToggleSave: (id: string) => void;
  hrefFor: (id: string) => string;
};

export function JobList({
  jobs,
  selectedId,
  saved,
  onToggleSave,
  hrefFor,
}: Props) {
  return (
    <ul className="flex flex-col gap-3" aria-label="Job results">
      {jobs.map((job, index) => {
        const selected = job.id === selectedId;
        return (
          <Fragment key={job.id}>
            {index === 3 && (
              <li>
                <SponsoredCard />
              </li>
            )}
            <li className="relative">
              <Link
                href={hrefFor(job.id)}
                replace
                scroll={false}
                aria-current={selected ? "true" : undefined}
                data-spotlight
                className={cn(
                  "flex gap-4 rounded-[1rem] border bg-paper p-5 pr-16 transition-[border-color,box-shadow,background-color] duration-200",
                  selected
                    ? "border-ink"
                    : "border-line hover:border-line-strong",
                )}
              >
                <span
                  className={cn(
                    "grid size-11 shrink-0 place-items-center rounded-xl transition-colors",
                    selected ? "bg-ink text-paper" : "bg-surface text-fg",
                  )}
                >
                  <CategoryIcon category={job.category} className="size-5" />
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block font-display text-lg leading-snug font-bold tracking-[-0.03em]">
                    {job.title}
                  </span>
                  <span className="mt-0.5 block text-sm text-ink-soft">
                    {job.company}
                  </span>
                  <span className="mt-3 flex flex-wrap items-center gap-x-3 gap-y-1.5 text-sm text-ink-soft">
                    <span className="inline-flex items-center gap-1">
                      <MapPin aria-hidden className="size-3.5 text-mute" />
                      {job.location}
                    </span>
                    <span className="rounded-full border border-line px-2 py-0.5 font-medium text-fg">
                      {job.type}
                    </span>
                    {job.featured && (
                      <span className="inline-flex items-center gap-1 rounded-full bg-accent/30 px-2 py-0.5 font-medium text-fg">
                        <Star aria-hidden className="size-3.5" />
                        Featured
                      </span>
                    )}
                    {job.salary && (
                      <span className="font-medium text-fg">
                        {formatSalary(job.salary)}
                      </span>
                    )}
                  </span>
                  <span className="mt-2 block text-xs text-mute">
                    Posted {formatDate(job.posted)}
                  </span>
                </span>
              </Link>
              <SaveButton
                saved={saved.has(job.id)}
                onToggle={() => onToggleSave(job.id)}
                title={job.title}
                className="absolute top-4 right-4"
              />
            </li>
          </Fragment>
        );
      })}
    </ul>
  );
}
