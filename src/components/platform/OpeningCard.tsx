"use client";

import { BadgeCheck, CalendarRange, ChevronDown, Inbox, Pause, Play, Star, Target, UserRoundCheck } from "lucide-react";
import { useState, type ReactNode } from "react";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { cn } from "@/lib/format";
import { dateRange, duration, formatPay, shortDate, timeAgo } from "@/lib/platform/format";
import { queueCounts } from "@/lib/platform/rotation";
import type { CardOpening } from "@/lib/platform/remoteViews";
import { platform } from "@/lib/platform/store";
import type { Member, Opening, OpeningStatus } from "@/lib/platform/types";
import { useSave } from "@/lib/useSave";
import { CloseOpening } from "./CloseOpening";
import { EditOpening, type OpeningChanges } from "./EditOpening";
import { RotationLine } from "./RotationLine";
import { Chip, KindChip, OpeningStatusChip } from "./ui";

/** One opening with its rotation line, for the employer and admin dashboards (demo store). */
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
  return (
    <OpeningCardView
      opening={opening}
      counts={queueCounts(opening)}
      employer={employer}
      defaultOpen={defaultOpen}
      line={<RotationLine opening={opening} members={members} view={view} />}
      onSetStatus={(status) => platform.setOpeningStatus(opening.id, status)}
    />
  );
}

/**
 * The card itself, whichever store the opening came from: its details, the
 * line (rendered by the caller, only once the card is opened) and the pause,
 * resume and close buttons. A failed change shows its message under them.
 */
export function OpeningCardView({
  opening,
  counts,
  applications = 0,
  employer,
  defaultOpen = false,
  line,
  featuredUntil,
  feature,
  onEdit,
  canEndWork = false,
  onSetStatus,
}: {
  opening: CardOpening;
  counts: { waiting: number; offered: number; accepted: number; toReview: number };
  /** How many people applied from the job board. */
  applications?: number;
  employer?: string;
  defaultOpen?: boolean;
  line: ReactNode;
  /** Set while a paid Featured listing is running. */
  featuredUntil?: string | null;
  /** The button that pays to feature it, when it can be. */
  feature?: ReactNode;
  /** Changes a role that is still running. */
  onEdit?: (changes: OpeningChanges) => Promise<unknown>;
  /** Closing it can also end the work of whoever said yes. */
  canEndWork?: boolean;
  onSetStatus: (status: OpeningStatus, endWork: boolean) => void | Promise<unknown>;
}) {
  const [open, setOpen] = useState(defaultOpen);
  const { save, busy, busyWith, error } = useSave();
  const panelId = `opening-${opening.id}`;
  const running = opening.status === "open" || opening.status === "paused";

  const change = (status: "open" | "paused") =>
    save(() => onSetStatus(status, false), {
      key: status,
      done: {
        open: `${opening.title} is open again, and offers carry on.`,
        paused: `${opening.title} is paused. No offers go out until you resume.`,
      }[status],
    });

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
            {running && counts.toReview > 0 && (
              <Chip tone="accent">
                <UserRoundCheck aria-hidden className="size-3.5" />
                {counts.toReview} to review
              </Chip>
            )}
            {applications > 0 && (
              <Chip tone="success">
                <Inbox aria-hidden className="size-3.5" />
                {applications} {applications === 1 ? "application" : "applications"}
              </Chip>
            )}
            {running && featuredUntil && (
              <Chip tone="accent">
                <Star aria-hidden className="size-3.5" />
                Featured until {shortDate(featuredUntil)}
              </Chip>
            )}
            <KindChip kind={opening.kind} />
            {opening.coverReason && <Chip>{opening.coverReason}</Chip>}
            {opening.requiredCredentials.map((c) => (
              <Chip key={c} tone="outline">
                <BadgeCheck aria-hidden className="size-3.5" />
                {c}
              </Chip>
            ))}
            <Chip>{formatPay(opening.pay)}</Chip>
            {opening.rotation ? (
              <Chip tone="accent">
                <CalendarRange aria-hidden className="size-3.5" />
                Group of {opening.rotation.groupSize}, {opening.rotation.stintWeeks}-week stints
              </Chip>
            ) : (
              <Chip>
                {opening.spots} {opening.spots === 1 ? "spot" : "spots"}
              </Chip>
            )}
            {(opening.niche || opening.openToAnyone) && (
              <Chip tone="outline">
                <Target aria-hidden className="size-3.5" />
                {opening.openToAnyone ? "Open to anyone" : opening.niche}
              </Chip>
            )}
          </span>
        </span>
        <span className="hidden shrink-0 flex-col items-end gap-1 text-right text-sm text-ink-soft sm:flex">
          {running && (
            <span>
              <strong className="font-semibold text-fg tabular-nums">{counts.waiting + counts.offered}</strong> in line
            </span>
          )}
          <span>
            <strong className="font-semibold text-fg tabular-nums">{counts.accepted}</strong>{" "}
            {opening.rotation ? (counts.accepted === 1 ? "stint booked" : "stints booked") : "said yes"}
          </span>
          <span className="text-mute">Posted {timeAgo(opening.posted)}</span>
        </span>
        <ChevronDown aria-hidden className={cn("mt-1 size-5 shrink-0 text-ink-soft transition-transform duration-300", open && "rotate-180")} />
      </button>

      {open && (
        <div id={panelId} className="animate-rise border-t border-line px-5 pt-5 pb-6 sm:px-6">
          <p className="mb-5 leading-relaxed text-ink-soft">{opening.summary}</p>
          <h3 className="mb-3 font-medium text-fg">The rotation</h3>
          {line}
          <div className="mt-6 flex flex-wrap gap-2 border-t border-line pt-5">
            {opening.status === "open" && (
              <Button size="sm" variant="outline" busy={busyWith === "paused"} disabled={busy} onClick={() => change("paused")}>
                <Pause aria-hidden className="size-3.5" />
                Pause offers
              </Button>
            )}
            {opening.status === "paused" && (
              <Button size="sm" busy={busyWith === "open"} disabled={busy} onClick={() => change("open")}>
                <Play aria-hidden className="size-3.5" />
                Resume offers
              </Button>
            )}
            {running && onEdit && <EditOpening opening={opening} onSave={onEdit} />}
            {opening.status === "open" && feature}
            {(running || (canEndWork && opening.status === "filled")) && (
              <CloseOpening title={opening.title} booked={canEndWork ? counts.accepted : 0} onClose={(endWork) => onSetStatus("closed", endWork)} />
            )}
          </div>
          {error && (
            <div className="mt-3">
              <FormMessage status="error" message={error} />
            </div>
          )}
        </div>
      )}
    </article>
  );
}