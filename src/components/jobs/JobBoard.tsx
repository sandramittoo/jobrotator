"use client";

import { Bookmark, FileText, Sparkles, Wifi } from "lucide-react";
import Link from "next/link";
import { useEffect, useMemo, useRef, useState, ViewTransition } from "react";
import { Sheet } from "@/components/ui/dialog";
import { isSampleJob, jobs, type Job } from "@/data/jobs";
import { useMediaQuery, useSavedJobs } from "@/lib/hooks";
import { usePostedJobs } from "@/lib/platform/postedJobs";
import { filterJobs, useJobQuery } from "@/lib/useJobQuery";
import { ApplyModal } from "./ApplyModal";
import { EmptyState } from "./EmptyState";
import { JobDetail } from "./JobDetail";
import { JobFilters, SmallToggle } from "./JobFilters";
import { Select } from "@/components/ui/fields";
import { JobList } from "./JobList";

export function JobBoard() {
  const { query, href, update, clearFilters, hasFilters } = useJobQuery();
  const { saved, toggle } = useSavedJobs();
  const isDesktop = useMediaQuery("(min-width: 1024px)");
  const [applyJob, setApplyJob] = useState<Job | null>(null);

  // Openings posted through the dashboards join the sample listings instantly.
  const posted = usePostedJobs();
  const all = useMemo(() => [...posted, ...jobs], [posted]);
  const results = useMemo(() => {
    const found = filterJobs(all, query, saved);
    // Featured openings first, then the other real ones, labelled samples last, each group in the chosen order.
    const real = found.filter((j) => !isSampleJob(j.id));
    return [...real.filter((j) => j.featured), ...real.filter((j) => !j.featured), ...found.filter((j) => isSampleJob(j.id))];
  }, [all, query, saved]);
  const linked = query.id ? (all.find((j) => j.id === query.id) ?? null) : null;
  // On desktop the detail pane always shows something: the linked job, else the first result.
  const selected = linked ?? (isDesktop ? (results[0] ?? null) : null);
  // Filters crossfade the list; picking a job (id) does not.
  const resultsKey = [query.q, query.category, query.location, query.type, query.remote, query.saved, query.sort].join("|");

  // Start each newly opened job at the top of the detail panel.
  const asideRef = useRef<HTMLElement>(null);
  const selectedId = selected?.id;
  useEffect(() => {
    asideRef.current?.scrollTo({ top: 0 });
  }, [selectedId]);

  const detail = (job: Job) => (
    <JobDetail
      job={job}
      saved={saved.has(job.id)}
      onToggleSave={() => toggle(job.id)}
      onApply={() => setApplyJob(job)}
      hrefFor={(id) => href({ id })}
    />
  );

  return (
    <>
      <JobFilters query={query} update={update} savedCount={saved.size} resultCount={results.length} />

      {/* Phones and tablets: the career tools stay one tap away above the results. */}
      <div className="mt-3 grid grid-cols-2 gap-2 lg:hidden">
        <Link
          href={href({ tool: "quiz" })}
          scroll={false}
          className="inline-flex h-11 items-center justify-center gap-2 rounded-xl bg-surface px-3 text-sm font-medium transition-colors hover:bg-tint"
        >
          <Sparkles aria-hidden className="size-4 text-ink" />
          Work style quiz
        </Link>
        <Link
          href={href({ tool: "cv" })}
          scroll={false}
          className="inline-flex h-11 items-center justify-center gap-2 rounded-xl bg-surface px-3 text-sm font-medium transition-colors hover:bg-tint"
        >
          <FileText aria-hidden className="size-4 text-ink" />
          CV builder
        </Link>
      </div>

      <div className="mt-6 flex flex-wrap items-center justify-between gap-3">
        <p aria-live="polite" className="text-sm font-medium text-ink-soft">
          {results.length} {results.length === 1 ? "role" : "roles"}
          {query.saved ? " saved" : " found"}
        </p>
        <div className="flex flex-wrap items-center gap-1.5">
          {hasFilters && (
            <button
              type="button"
              onClick={clearFilters}
              className="mr-2 text-sm font-medium text-fg underline underline-offset-4"
            >
              Clear filters
            </button>
          )}
          <div className="hidden items-center gap-1.5 lg:flex">
            <SmallToggle pressed={query.remote} onClick={() => update({ remote: !query.remote })} label="Remote only">
              <Wifi aria-hidden className="size-4" />
            </SmallToggle>
            <SmallToggle pressed={query.saved} onClick={() => update({ saved: !query.saved })} label={`Saved ${saved.size}`}>
              <Bookmark aria-hidden className={query.saved ? "size-4 fill-current" : "size-4"} />
            </SmallToggle>
            <div className="w-40">
              <Select
                label="Sort by"
                hideLabel
                value={query.sort}
                onChange={(e) => update({ sort: e.target.value })}
                options={[
                  { value: "newest", label: "Newest first" },
                  { value: "salary", label: "Highest pay" },
                ]}
                className="h-10! rounded-xl! text-sm"
              />
            </div>
          </div>
        </div>
      </div>

      {results.length === 0 ? (
        <EmptyState savedView={query.saved} onClear={clearFilters} />
      ) : (
        <div className="mt-4 grid gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.25fr)] lg:items-start">
          <ViewTransition key={resultsKey} name="job-results" share="auto" enter="auto" default="none">
          <JobList
            jobs={results}
            selectedId={isDesktop ? (selected?.id ?? null) : null}
            saved={saved}
            onToggleSave={toggle}
            hrefFor={(id) => href({ id })}
          />
          </ViewTransition>
          {isDesktop && selected && (
            <aside
              ref={asideRef}
              aria-label="Job details"
              className="sticky top-24 max-h-[calc(100dvh-7.5rem)] overflow-y-auto overscroll-contain rounded-[1rem] border border-line bg-paper"
            >
              {detail(selected)}
            </aside>
          )}
        </div>
      )}

      {!isDesktop && (
        <Sheet
          open={Boolean(linked)}
          onClose={() => update({ id: null })}
          title={linked ? linked.title : "Job details"}
          hideTitle
          contentKey={linked?.id}
        >
          {linked && detail(linked)}
        </Sheet>
      )}

      <ApplyModal job={applyJob} onClose={() => setApplyJob(null)} />
    </>
  );
}
