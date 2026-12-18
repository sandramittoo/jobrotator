"use client";

import { useMemo } from "react";
import type { Job, JobType } from "@/data/jobs";
import { remoteEnabled } from "./index";
import { useJobs } from "./remote";
import { jobFromApi } from "./remoteViews";
import { usePlatform } from "./store";
import type { Opening, PlatformState } from "./types";

function jobType(o: Opening): JobType {
  if (o.kind === "contract") return "Contract";
  if (o.kind === "permanent") return o.hours === "full" ? "Full-time" : "Part-time";
  return "Rotational";
}

export function openingToJob(o: Opening, state: PlatformState): Job {
  return {
    id: o.id,
    title: o.title,
    company: state.employers.find((e) => e.id === o.employerId)?.name ?? "Employer",
    location: o.location,
    workplace: o.workplace,
    type: jobType(o),
    category: o.field,
    salary: o.pay ? { min: o.pay.amount, max: o.pay.amount, period: o.pay.period } : undefined,
    posted: o.posted.slice(0, 10),
    summary: o.summary,
    responsibilities: [],
    requirements: [...o.requiredCredentials.map((c) => `${c} (required)`), ...o.requirements],
  };
}

/** Demo: openings posted through the dashboards, from the browser store. */
function useDemoPostedJobs(): Job[] {
  const state = usePlatform();
  return useMemo(
    () =>
      state
        ? state.openings
            .filter((o) => o.origin === "posted" && o.status === "open")
            .map((o) => openingToJob(o, state))
        : [],
    [state],
  );
}

/** API: the open posted openings the API lists, salary in dollars. */
function useApiPostedJobs(): Job[] {
  const { data } = useJobs();
  return useMemo(() => (data ?? []).map(jobFromApi), [data]);
}

/**
 * Openings posted through the employer or admin dashboards, as job board
 * listings. They appear the moment they are posted. Picked once per build:
 * the API when it is on, the demo store otherwise.
 */
export const usePostedJobs: () => Job[] = remoteEnabled ? useApiPostedJobs : useDemoPostedJobs;
