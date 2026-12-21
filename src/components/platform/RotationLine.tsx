"use client";

import { BadgeCheck, CalendarRange, Info, Mail, MapPin, Phone, SkipForward, Square } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { cn } from "@/lib/format";
import { dateRange, TIER_LABELS, timeLeft } from "@/lib/platform/format";
import { businessDay } from "@/lib/platform/rotation";
import { platform } from "@/lib/platform/store";
import type { Member, Opening, OpeningStatus, QueueState, RotationPlan } from "@/lib/platform/types";
import { BuyoutControl } from "./BuyoutControl";
import { Chip, QueueStateChip } from "./ui";

const SHOWN = 6;

/**
 * The line of people for one opening, in rotation order.
 *
 * Employers see who is in line only by their match ("Candidate 2, primary
 * skill, same city"). A name and contact details appear once that person
 * says yes, so nobody is picked or skipped for who they are.
 */
export function RotationLine({
  opening,
  members,
  view,
}: {
  opening: Opening;
  members: Map<string, Member>;
  view: "employer" | "admin";
}) {
  const rows: LineRow[] = opening.queue.map((entry, i) => {
    const m = members.get(entry.memberId);
    const reveal = view === "admin" || entry.state === "accepted";
    return {
      key: entry.memberId,
      name: reveal && m ? m.name : `Candidate ${i + 1}`,
      tier: entry.tier,
      sameCity: entry.sameCity,
      state: entry.state,
      respondBy: entry.respondBy,
      contact: entry.state === "accepted" && m ? { email: m.email, phone: m.phone } : undefined,
      stintStart: entry.stintStart ?? null,
      stintEnd: entry.stintEnd ?? null,
      extra:
        entry.state === "accepted" && m && view === "employer" ? (
          <BuyoutControl member={m} employerId={opening.employerId} openingId={opening.id} role={opening.title} />
        ) : undefined,
    };
  });
  // The demo store answers with a result instead of an HTTP error; the messages match the API's.
  const onPass = async (reason: string) => {
    if (!platform.passOnNext(opening.id, opening.employerId, reason)) throw new Error("Nobody is next in line to pass on.");
  };
  const onEndStint = async () => {
    const result = platform.endStint(opening.id, opening.employerId);
    if (result === "none") throw new Error("No stint is under way on this role.");
    if (result === "already") throw new Error("This stint already ends today.");
  };
  return (
    <RotationLineView
      rows={rows}
      status={opening.status}
      requiredCredentials={opening.requiredCredentials}
      view={view}
      rotation={opening.rotation ?? null}
      openToAnyone={opening.openToAnyone ?? false}
      onPass={view === "employer" ? onPass : undefined}
      onEndStint={view === "employer" ? onEndStint : undefined}
    />
  );
}

/** One person in a line, ready to show: the caller decides what may be revealed. */
export type LineRow = {
  key: string;
  /** Their name once it may be shown, otherwise "Candidate 2". */
  name: string;
  tier: number;
  sameCity: boolean;
  state: QueueState;
  respondBy: string | null;
  /** Shown once they said yes, where the viewer may see it. */
  contact?: { email: string; phone: string };
  /** Under an accepted row, such as the buyout control. */
  extra?: ReactNode;
  /** A booked stint on a rotation role, first and last day. */
  stintStart?: string | null;
  stintEnd?: string | null;
};

/**
 * A rotation role's line in turn order: booked stints (soonest first), then
 * whoever holds the offer, then the line. Finished and passed entries go last.
 * Mirrors rotationGroup in rotation.ts.
 */
function turnOrder(rows: LineRow[], today: string) {
  const booked = rows
    .filter((r) => r.state === "accepted" && (r.stintEnd ?? "") >= today)
    .sort((a, b) => (a.stintStart ?? "").localeCompare(b.stintStart ?? ""));
  const offered = rows.filter((r) => r.state === "offered");
  const waiting = rows.filter((r) => r.state === "waiting");
  const live = [...booked, ...offered, ...waiting];
  return { live, rest: rows.filter((r) => !live.includes(r)) };
}

/** The line markup, whichever store the rows came from. */
export function RotationLineView({
  rows: allRows,
  status,
  requiredCredentials,
  view,
  rotation = null,
  openToAnyone = false,
  onPass,
  onEndStint,
}: {
  rows: LineRow[];
  status: OpeningStatus;
  requiredCredentials: string[];
  view: "employer" | "admin";
  /** Set for a rotation role: the line is shown in turn order, with the group marked. */
  rotation?: RotationPlan | null;
  /** Everyone matches equally, so the skill match says nothing and is left out. */
  openToAnyone?: boolean;
  /** Employer only: pass on the next person, with a reason for Job Rotator staff. */
  onPass?: (reason: string) => Promise<unknown>;
  /** Employer only: the stint under way finishes today. */
  onEndStint?: () => Promise<unknown>;
}) {
  const [all, setAll] = useState(false);
  const today = businessDay(new Date());
  // Once an opening is filled or closed, people still waiting were never needed.
  const settled = status === "filled" || status === "closed" ? allRows.filter((e) => e.state !== "waiting") : allRows;
  const order = rotation ? turnOrder(settled, today) : null;
  const queue = order ? [...order.live, ...order.rest] : settled;
  const groupEnds = order && rotation ? Math.min(rotation.groupSize, order.live.length) : 0;
  // A rotation always shows its whole group.
  const limit = Math.max(SHOWN, groupEnds);
  const rows = all ? queue : queue.slice(0, limit);
  const onStintNow = (r: LineRow) =>
    r.state === "accepted" && !!r.stintStart && r.stintStart <= today && (r.stintEnd ?? "") >= today;
  const underway = order?.live.find(onStintNow);
  const someoneNext = allRows.some((r) => r.state === "offered" || r.state === "waiting");
  const controls =
    status === "open" && (onPass || onEndStint) ? (
      <LineControls
        onPass={someoneNext ? onPass : undefined}
        onEndStint={underway && underway.stintEnd !== today ? onEndStint : undefined}
        endingName={underway?.name}
      />
    ) : null;

  if (queue.length === 0) {
    return (
      <p className="rounded-xl bg-surface px-4 py-5 text-ink-soft">
        Nobody matches this opening yet. New members who fit join the line automatically.
      </p>
    );
  }

  return (
    <div>
      {rotation && (
        <p className="mb-3 flex flex-wrap items-center gap-2 text-sm text-ink-soft">
          <Chip tone="accent">
            <CalendarRange aria-hidden className="size-3.5" />
            Rotation group
          </Chip>
          {rotation.groupSize} people take turns, {rotation.stintWeeks}-week stints, one at a time.
        </p>
      )}
      <ol className="flex flex-col gap-2">
        {rows.map((entry, i) => {
          const stintOver = entry.state === "accepted" && !!entry.stintEnd && entry.stintEnd < today;
          const done = entry.state === "declined" || entry.state === "expired" || entry.state === "skipped" || stintOver;
          const onStint = onStintNow(entry);
          return (
            <li key={entry.key}>
              {order && i > 0 && i === groupEnds && i < order.live.length && (
                <p className="mt-2 mb-1 text-sm font-medium text-ink-soft">In line for a place in the group</p>
              )}
              {order && i > 0 && i === order.live.length && (
                <p className="mt-2 mb-1 text-sm font-medium text-ink-soft">Earlier this round</p>
              )}
              <div
                className={cn(
                  "flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl border px-4 py-3 transition-colors",
                  entry.state === "offered" && "border-accent bg-accent-soft/50",
                  entry.state === "accepted" && !done && "border-success/30 bg-[#e6f4ec]/60",
                  entry.state === "waiting" && "border-line",
                  done && "border-line bg-surface/60 text-mute",
                )}
              >
                <span
                  className={cn(
                    "grid size-9 shrink-0 place-items-center rounded-full font-display text-sm font-bold tabular-nums",
                    done ? "bg-line text-mute" : "bg-ink text-paper",
                  )}
                >
                  {i + 1}
                </span>
                <div className="min-w-0 flex-1">
                  <p className={cn("font-medium", done ? "text-mute line-through decoration-1" : "text-fg")}>{entry.name}</p>
                  <p className="mt-0.5 flex flex-wrap items-center gap-x-2 text-sm text-ink-soft">
                    {!openToAnyone && (
                      <>
                        <span>{TIER_LABELS[entry.tier] ?? TIER_LABELS[0]}</span>
                        <span aria-hidden>·</span>
                      </>
                    )}
                    <span className="inline-flex items-center gap-1">
                      <MapPin aria-hidden className="size-3.5" />
                      {entry.sameCity ? "Same city" : "Will travel"}
                    </span>
                    {requiredCredentials.length > 0 && (
                      <>
                        <span aria-hidden>·</span>
                        <span className="inline-flex items-center gap-1">
                          <BadgeCheck aria-hidden className="size-3.5" />
                          Certificates checked
                        </span>
                      </>
                    )}
                    {entry.state === "offered" && entry.respondBy && (
                      <>
                        <span aria-hidden>·</span>
                        <span>Answer due {timeLeft(entry.respondBy)}</span>
                      </>
                    )}
                  </p>
                  {entry.stintStart && entry.state === "accepted" && (
                    <p className="mt-1 inline-flex items-center gap-1.5 text-sm font-medium text-fg">
                      <CalendarRange aria-hidden className="size-3.5" />
                      {onStint ? "On a stint now" : done ? "Stint worked" : "Next stint"}:{" "}
                      {dateRange(entry.stintStart, entry.stintEnd ?? null)}
                    </p>
                  )}
                  {entry.contact && (
                    <p className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-sm text-fg">
                      <a href={`mailto:${entry.contact.email}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                        <Mail aria-hidden className="size-3.5" />
                        {entry.contact.email}
                      </a>
                      {entry.contact.phone && (
                        <a href={`tel:${entry.contact.phone.replace(/\s/g, "")}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                          <Phone aria-hidden className="size-3.5" />
                          {entry.contact.phone}
                        </a>
                      )}
                    </p>
                  )}
                  {entry.extra && <div className="mt-3">{entry.extra}</div>}
                </div>
                <QueueStateChip state={entry.state} />
              </div>
            </li>
          );
        })}
      </ol>
      {queue.length > limit ? (
        <button
          type="button"
          onClick={() => setAll((v) => !v)}
          className="mt-3 text-sm font-medium text-fg underline decoration-line-strong underline-offset-4 hover:decoration-ink"
        >
          {all ? "Show fewer" : `Show all ${queue.length} in line`}
        </button>
      ) : null}
      {controls}
      <p className="mt-4 flex items-start gap-2 text-sm text-mute">
        <Info aria-hidden className="mt-0.5 size-3.5 shrink-0" />
        {rotation
          ? view === "employer"
            ? "Turns go to whoever has waited longest since their last stint. After a stint, that person goes to the back of the line. Everyone here has signed the member agreement and confirmed their phone. Names appear when someone says yes."
            : "Turn order: longest wait since the last stint or joining, then application date, then join date. Membership plan never changes a place."
          : view === "employer"
            ? "The order is set by skill match, then city, then who has waited longest. Everyone here has signed the member agreement and confirmed their phone. Names appear when someone says yes."
            : "Order: skill match, then city, then longest wait, then join date. Membership plan never changes a place."}
      </p>
    </div>
  );
}

/**
 * The employer's two levers on a line: pass on the next person (with a reason
 * Job Rotator staff read) and end the stint under way. Each opens inline and
 * shows the server's message if it fails.
 */
function LineControls({
  onPass,
  onEndStint,
  endingName,
}: {
  onPass?: (reason: string) => Promise<unknown>;
  onEndStint?: () => Promise<unknown>;
  endingName?: string;
}) {
  const [open, setOpen] = useState<"pass" | "end" | null>(null);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [done, setDone] = useState("");

  if (!onPass && !onEndStint && !done) return null;

  function toggle(which: "pass" | "end") {
    setOpen((v) => (v === which ? null : which));
    setError("");
    setDone("");
  }

  async function run(action: () => Promise<unknown>, message: string) {
    setBusy(true);
    setError("");
    try {
      await action();
      setOpen(null);
      setReason("");
      setDone(message);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  function pass(e: FormEvent) {
    e.preventDefault();
    const clean = reason.trim();
    if (clean.length < 10 || clean.length > 500) {
      setError("Say why you are passing, in 10 to 500 characters.");
      return;
    }
    void run(() => onPass!(clean), "Passed. The next person in line has been offered it.");
  }

  return (
    <div className="mt-4 border-t border-line pt-4">
      <div className="flex flex-wrap gap-2">
        {onPass && (
          <Button size="sm" variant="outline" aria-expanded={open === "pass"} onClick={() => toggle("pass")}>
            <SkipForward aria-hidden className="size-3.5" />
            Pass on the next person
          </Button>
        )}
        {onEndStint && (
          <Button size="sm" variant="outline" aria-expanded={open === "end"} onClick={() => toggle("end")}>
            <Square aria-hidden className="size-3.5" />
            End stint early
          </Button>
        )}
      </div>

      {open === "pass" && onPass && (
        <form noValidate onSubmit={pass} className="mt-3 flex animate-rise flex-col gap-3 rounded-xl bg-surface p-4">
          <Textarea
            label="Why are you passing?"
            hint="Job Rotator staff read every reason. The person never sees it."
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            rows={3}
            maxLength={500}
          />
          <div className="flex flex-wrap gap-2">
            <Button type="submit" size="sm" disabled={busy}>
              {busy ? "Passing..." : "Pass and offer the next person"}
            </Button>
            <Button size="sm" variant="ghost" onClick={() => toggle("pass")} disabled={busy}>
              Cancel
            </Button>
          </div>
        </form>
      )}

      {open === "end" && onEndStint && (
        <div className="mt-3 flex animate-rise flex-col gap-3 rounded-xl bg-surface p-4">
          <p className="text-sm text-fg">
            {endingName ? `${endingName}'s` : "Their"} stint ends today. They are free from tomorrow.
          </p>
          <div className="flex flex-wrap gap-2">
            <Button size="sm" disabled={busy} onClick={() => void run(onEndStint, "The stint ends today.")}>
              {busy ? "Ending..." : "Yes, end it today"}
            </Button>
            <Button size="sm" variant="ghost" onClick={() => toggle("end")} disabled={busy}>
              Cancel
            </Button>
          </div>
        </div>
      )}

      {error && (
        <div className="mt-3">
          <FormMessage status="error" message={error} />
        </div>
      )}
      {done && !error && (
        <div className="mt-3">
          <FormMessage status="success" message={done} />
        </div>
      )}
    </div>
  );
}
