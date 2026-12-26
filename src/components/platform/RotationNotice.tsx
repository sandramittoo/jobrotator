"use client";

import { CalendarCheck, RefreshCcw } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import {
  dateRange,
  formatPay,
  ordinal,
  shortDate,
} from "@/lib/platform/format";
import type { MemberWork } from "@/lib/platform/remote";
import { payFromApi } from "@/lib/platform/remoteViews";
import type { Opening } from "@/lib/platform/types";
import { toast } from "@/lib/toast";
import { LeaveWork, type OnLeave } from "./LeaveWork";
import { Chip, Panel, PanelTitle } from "./ui";

/** The member's turn in a rotation group: "3rd of 6". */
export type TurnItem = {
  openingId: string;
  title: string;
  employer: string;
  turn: number;
  of: number;
  stintWeeks: number;
  /** They hold the offer for the next stint right now. */
  offered: boolean;
};

/**
 * The work the member has said yes to, each with a way out, then the rotation
 * groups they are in and their turn in each. Nothing when there are neither.
 */
export function RotationBanner({
  work,
  turns,
  today,
  onLeave,
}: {
  work: MemberWork[];
  turns: TurnItem[];
  today: string;
  onLeave: OnLeave;
}) {
  if (work.length === 0 && turns.length === 0) return null;
  const rotating = turns.length > 0 || work.some((w) => w.rotation);
  return (
    <section
      aria-labelledby="rotation-title"
      className="on-ink rounded-[0.875rem] bg-ink p-5 text-paper sm:p-6"
    >
      <h2
        id="rotation-title"
        className="flex items-center gap-2 font-display text-xl font-bold tracking-[-0.02em]"
      >
        {rotating ? (
          <RefreshCcw aria-hidden className="size-5 text-accent" />
        ) : (
          <CalendarCheck aria-hidden className="size-5 text-accent" />
        )}
        {rotating ? "You are in rotation" : "Your work"}
      </h2>
      <ul className="mt-4 flex flex-col gap-3">
        {work.map((w) => {
          const now = w.start <= today;
          const what = w.rotation
            ? now
              ? "On your stint now"
              : "Your stint is booked"
            : now
              ? "Working now"
              : "Booked";
          return (
            <li
              key={`work-${w.openingId}-${w.start}`}
              className="flex flex-wrap items-center gap-x-4 gap-y-3 rounded-xl bg-paper/10 p-4"
            >
              <CalendarCheck
                aria-hidden
                className="size-5 shrink-0 text-accent"
              />
              <p className="min-w-0 flex-1 basis-52">
                <strong className="font-semibold">{what}:</strong> {w.title} at{" "}
                {w.employer}
                <span className="block text-sm text-paper/80">
                  {w.end === today
                    ? "Today is your last day"
                    : w.end
                      ? dateRange(w.start, w.end)
                      : `From ${shortDate(w.start, true)}, with no end date`}
                  {w.location && ` · ${w.workplace === "Remote" ? "Remote" : w.location}`}
                  {w.pay !== undefined && ` · ${formatPay(payFromApi(w.pay))}`}
                </span>
                {w.contactEmail && (
                  <span className="mt-1 block text-sm text-paper/80">
                    Ask for {w.contact}:{" "}
                    <a href={`mailto:${w.contactEmail}`} className="break-words text-paper underline underline-offset-4">
                      {w.contactEmail}
                    </a>
                  </span>
                )}
              </p>
              <LeaveWork work={w} today={today} onLeave={onLeave} />
            </li>
          );
        })}
        {turns.map((t) => (
          <li
            key={`turn-${t.openingId}`}
            className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-xl bg-paper/10 p-4"
          >
            <span className="grid size-9 shrink-0 place-items-center rounded-full bg-accent font-display text-sm font-bold text-ink">
              {ordinal(t.turn)}
            </span>
            <p className="min-w-0 flex-1">
              <strong className="font-semibold">
                {t.title} at {t.employer}
              </strong>
              <span className="block text-sm text-paper/80">
                {t.offered
                  ? `It is your turn: the next ${t.stintWeeks}-week stint is yours to accept above.`
                  : `You are ${ordinal(t.turn)} of ${t.of}. Each stint is ${t.stintWeeks} weeks, and we email you when yours is offered.`}
              </span>
            </p>
          </li>
        ))}
      </ul>
    </section>
  );
}

/** One open role in the "you can apply" list. */
export type ApplyItem = {
  opening: Pick<
    Opening,
    | "id"
    | "title"
    | "field"
    | "location"
    | "start"
    | "pay"
    | "rotation"
    | "niche"
    | "openToAnyone"
  >;
  employer: string;
  applied: boolean;
  inLine: boolean;
  /** In the line, and waiting for the company to accept them into its rotation group. */
  inReview: boolean;
  /** How many people are in the line right now. */
  inLineNow: number;
};

/**
 * Roles outside the member's usual niche that they meet the requirements for.
 * Applying puts them in the line; it never moves them ahead of anyone who has
 * waited longer.
 */
export function ApplyPanel({
  roles,
  onApply,
  onWithdraw,
  onAddResume,
}: {
  roles: ApplyItem[];
  /** Set when they have no resume for a company to open: goes to where they add one. */
  onAddResume?: () => void;
  /** Resolves with an error message, or null when it worked. */
  onApply: (openingId: string) => Promise<string | null>;
  onWithdraw: (openingId: string) => Promise<string | null>;
}) {
  const [busy, setBusy] = useState<string | null>(null);
  const [failure, setFailure] = useState<{
    id: string;
    message: string;
  } | null>(null);
  const [all, setAll] = useState(false);
  if (roles.length === 0) return null;
  // A long list would leave a hole beside it, so it starts short. Never hide one they applied to, or hide just one.
  const first = roles.filter((r, i) => i < 3 || r.applied);
  const short = !all && roles.length - first.length > 1;

  async function run(
    id: string,
    action: (openingId: string) => Promise<string | null>,
    done: string,
  ) {
    setBusy(id);
    setFailure(null);
    const message = await action(id);
    if (message) setFailure({ id, message });
    else toast(done);
    setBusy(null);
  }

  return (
    <Panel>
      <PanelTitle id="apply-title">Roles you can apply to</PanelTitle>
      <p className="-mt-2 mb-4 text-mute">
        These do not match your skills exactly, but you meet what they ask for.
        Applying puts you in the line, behind anyone who has waited longer. The
        company sees your first name and your resume.
      </p>
      {onAddResume && (
        <div className="mb-4 flex flex-wrap items-center gap-3 rounded-xl bg-surface px-4 py-3">
          <p className="min-w-0 flex-1 text-sm text-fg">
            You have not added a resume yet, so companies only see your skills.
          </p>
          <Button size="sm" variant="outline" onClick={onAddResume}>
            Add your resume
          </Button>
        </div>
      )}
      <ul className="flex flex-col divide-y divide-line">
        {(short ? first : roles).map(({ opening: o, employer, applied, inLine, inReview, inLineNow }) => (
          <li
            key={o.id}
            className="flex flex-wrap items-center gap-x-4 gap-y-2 py-4"
          >
            <div className="min-w-0 flex-1">
              <p className="font-semibold text-fg">{o.title}</p>
              <p className="text-sm text-mute">
                {employer} · {o.location} · {formatPay(o.pay)} · from{" "}
                {shortDate(o.start)}
              </p>
              <p className="mt-0.5 text-sm text-ink-soft">
                {inLineNow === 0 ? "Nobody is in line yet" : `${inLineNow} ${inLineNow === 1 ? "person" : "people"} in line now`}
              </p>
              <div className="mt-2 flex flex-wrap gap-2">
                {o.rotation && (
                  <Chip tone="accent">
                    Rotation: {o.rotation.stintWeeks}-week stints
                  </Chip>
                )}
                {o.openToAnyone ? (
                  <Chip tone="outline">Open to anyone</Chip>
                ) : (
                  o.niche && <Chip tone="outline">{o.niche}</Chip>
                )}
                {applied && (
                  <Chip tone="success">
                    {inReview
                      ? "Applied: with the company"
                      : inLine
                        ? "Applied: in line"
                        : "Applied"}
                  </Chip>
                )}
              </div>
              {failure?.id === o.id && (
                <FormMessage status="error" message={failure.message} />
              )}
            </div>
            {applied ? (
              <Button
                size="sm"
                variant="ghost"
                busy={busy === o.id}
                onClick={() => run(o.id, onWithdraw, `You have withdrawn from ${o.title}.`)}
              >
                {busy === o.id ? "Withdrawing..." : "Withdraw"}
              </Button>
            ) : (
              <Button
                size="sm"
                busy={busy === o.id}
                onClick={() => run(o.id, onApply, `You have applied for ${o.title}.`)}
              >
                {busy === o.id ? "Applying..." : "Apply"}
              </Button>
            )}
          </li>
        ))}
      </ul>
      {short && (
        <Button size="sm" variant="outline" className="mt-2 self-start" onClick={() => setAll(true)}>
          Show all {roles.length} roles
        </Button>
      )}
    </Panel>
  );
}
