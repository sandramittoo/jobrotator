"use client";

import { BadgeCheck, ChevronDown, Pause, Play, X } from "lucide-react";
import { useState } from "react";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { Button } from "@/components/ui/Button";
import { cn } from "@/lib/format";
import { dateRange, duration, formatPay, timeAgo } from "@/lib/platform/format";
import { queueCounts } from "@/lib/platform/rotation";
import { platform } from "@/lib/platform/store";
import type { Member, Opening } from "@/lib/platform/types";
import { RotationLine } from "./RotationLine";
import { Chip, KindChip, OpeningStatusChip } from "./ui";

/** One opening with its rotation line, for the employer and admin dashboards. */
export function OpeningCard({
  opening,
  members,
  employer,
  view,
  defaultOpen = false,
}: {
  opening: Opening;
  members: Map<string, Member>;
  employer?: string;
  view: "employer" | "admin";
  defaultOpen?: boolean;
}) {
  const [open, setOpen] = useState(defaultOpen);
  const counts = queueCounts(opening);
  const panelId = `opening-${opening.id}`;

  return (
    <article className={cn("rounded-[1rem] border bg-paper transition-colors", open ? "border-line-strong" : "border-line")}>
      <button
        type="button"
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((v) => !v)}
        className="flex w-full items-start gap-4 rounded-[1rem] p-5 text-left sm:p-6"
      >
        <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-surface text-fg">
          <CategoryIcon category={opening.field} className="size-5" />
        </span>
        <span className="min-w-0 flex-1">
          <span className="flex flex-wrap items-center gap-2">
            <span className="font-display text-xl font-bold tracking-[-0.03em]">{opening.title}</span>
            <OpeningStatusChip status={opening.status} />
          </span>
          <span className="mt-1 block text-sm text-ink-soft">
            {employer && <>{employer} · </>}
            {opening.location} · {dateRange(opening.start, opening.end)} · {duration(opening.start, opening.end)}
          </span>
          <span className="mt-2.5 flex flex-wrap gap-1.5">
            <KindChip kind={opening.kind} />
            {opening.coverReason && <Chip>{opening.coverReason}</Chip>}
            {opening.requiredCredentials.map((c) => (
              <Chip key={c} tone="outline">
                <BadgeCheck aria-hidden className="size-3.5" />
                {c}
              </Chip>
            ))}
            <Chip>{formatPay(opening.pay)}</Chip>
            <Chip>
              {opening.spots} {opening.spots === 1 ? "spot" : "spots"}
            </Chip>
          </span>
        </span>
        <span className="hidden shrink-0 flex-col items-end gap-1 text-right text-sm text-ink-soft sm:flex">
          {(opening.status === "open" || opening.status === "paused") && (
            <span>
              <strong className="font-semibold text-fg tabular-nums">{counts.waiting + counts.offered}</strong> in line
            </span>
          )}
          <span>
            <strong className="font-semibold text-fg tabular-nums">{counts.accepted}</strong> said yes
          </span>
          <span className="text-mute">Posted {timeAgo(opening.posted)}</span>
        </span>
        <ChevronDown aria-hidden className={cn("mt-1 size-5 shrink-0 text-ink-soft transition-transform duration-300", open && "rotate-180")} />
      </button>

      {open && (
        <div id={panelId} className="animate-rise border-t border-line px-5 pt-5 pb-6 sm:px-6">
          <p className="mb-5 leading-relaxed text-ink-soft">{opening.summary}</p>
          <h3 className="mb-3 font-medium text-fg">The rotation</h3>
          <RotationLine opening={opening} members={members} view={view} />
          <div className="mt-6 flex flex-wrap gap-2 border-t border-line pt-5">
            {opening.status === "open" && (
              <Button size="sm" variant="outline" onClick={() => platform.setOpeningStatus(opening.id, "paused")}>
                <Pause aria-hidden className="size-3.5" />
                Pause offers
              </Button>
            )}
            {opening.status === "paused" && (
              <Button size="sm" onClick={() => platform.setOpeningStatus(opening.id, "open")}>
                <Play aria-hidden className="size-3.5" />
                Resume offers
              </Button>
            )}
            {(opening.status === "open" || opening.status === "paused") && (
              <Button
                size="sm"
                variant="ghost"
                onClick={() => {
                  if (window.confirm(`Close "${opening.title}"? Anyone in line is released.`))
                    platform.setOpeningStatus(opening.id, "closed");
                }}
              >
                <X aria-hidden className="size-3.5" />
                Close opening
              </Button>
            )}
          </div>
        </div>
      )}
    </article>
  );
}
