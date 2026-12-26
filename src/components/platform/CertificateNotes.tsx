"use client";

import { CircleAlert, KeyRound } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { Panel, PanelTitle } from "./ui";

/** Certificates staff could not accept, each with their reason, until a new one is sent. */
export function RejectedCertificates({ rejected, onFix }: { rejected: { id: string; name: string; reason: string }[]; onFix: () => void }) {
  if (rejected.length === 0) return null;
  return (
    <ul className="flex flex-col gap-3">
      {rejected.map((c) => (
        <li key={c.id} className="flex flex-wrap items-center gap-4 rounded-[0.875rem] border border-accent bg-accent-soft/50 p-5">
          <CircleAlert aria-hidden className="size-5 shrink-0 text-ink" />
          <div className="min-w-0 flex-1 basis-60">
            <p className="font-medium text-fg">We could not accept your {c.name}</p>
            <p className="text-sm break-words text-ink-soft">{c.reason}</p>
          </div>
          <Button size="sm" onClick={onFix}>
            Send a new one
          </Button>
        </li>
      ))}
    </ul>
  );
}

export type Door = {
  id: string;
  title: string;
  /** Company, place and dates. */
  meta: string;
  missing: string[];
  /** They have it, but it runs out before the work starts. */
  renew: boolean;
};

/** Roles that fit a member except for a certificate, and which one would put them in line. */
export function OpenDoors({ doors, onFix }: { doors: Door[]; onFix: () => void }) {
  if (doors.length === 0) return null;
  return (
    <Panel>
      <PanelTitle>Open more doors</PanelTitle>
      <ul className="flex flex-col gap-3">
        {doors.map((d) => (
          <li key={d.id} className="flex flex-wrap items-center gap-4 rounded-xl bg-surface p-4">
            <span className="grid size-10 shrink-0 place-items-center rounded-full bg-accent text-fg">
              <KeyRound aria-hidden className="size-4" />
            </span>
            <div className="min-w-0 flex-1 basis-52">
              <p className="font-medium text-fg">
                {d.renew ? "Renew" : "Get"} {d.missing.join(" and ")} to join the line for {d.title}
              </p>
              <p className="text-sm text-ink-soft">{d.meta}</p>
            </div>
            <Button size="sm" variant="outline" onClick={onFix}>
              {d.renew ? "Update certificate" : "Add certificate"}
            </Button>
          </li>
        ))}
      </ul>
    </Panel>
  );
}
