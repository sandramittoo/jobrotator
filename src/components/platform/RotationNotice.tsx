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
import type { Opening } from "@/lib/platform/types";
import { Chip, Panel, PanelTitle } from "./ui";

/** A stint the member has booked or is working. */
export type StintItem = {
  openingId: string;
  title: string;
  employer: string;
  start: string;
  end: string;
};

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
 * "You are in rotation": the stints the member has booked, then the rotation
 * groups they are in and their turn in each. Nothing when there are neither.
 */
export function RotationBanner({
  stints,
  turns,
  today,
}: {
  stints: StintItem[];
  turns: TurnItem[];
  today: string;
}) {
  if (stints.length === 0 && turns.length === 0) return null;
  return (
    <section
      aria-labelledby="rotation-title"
      className="rounded-[0.875rem] bg-ink p-5 text-paper sm:p-6"
    >
      <h2
        id="rotation-title"
        className="flex items-center gap-2 font-display text-xl font-bold tracking-[-0.02em]"
      >
        <RefreshCcw aria-hidden className="size-5 text-accent" />
        You are in rotation
      </h2>
      <ul className="mt-4 flex flex-col gap-3">
        {stints.map((s) => {
          const now = s.start <= today;
          return (
            <li
              key={`stint-${s.openingId}-${s.start}`}
              className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-xl bg-paper/10 p-4"
            >
              <CalendarCheck
                aria-hidden
                className="size-5 shrink-0 text-accent"
              />
              <p className="min-w-0 flex-1">
                <strong className="font-semibold">
                  {now ? "On your stint now" : "Your stint is booked"}:
                </strong>{" "}
                {s.title} at {s.employer}
              </p>
              <span className="text-sm text-paper/80">
                {dateRange(s.start, s.end)}
              </span>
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
  if (roles.length === 0) return null;

  async function run(
    id: string,
    action: (openingId: string) => Promise<string | null>,
  ) {
    setBusy(id);
    setFailure(null);
    const message = await action(id);
    if (message) setFailure({ id, message });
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
        {roles.map(({ opening: o, employer, applied, inLine, inReview }) => (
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
                disabled={busy === o.id}
                onClick={() => run(o.id, onWithdraw)}
              >
                {busy === o.id ? "Withdrawing..." : "Withdraw"}
              </Button>
            ) : (
              <Button
                size="sm"
                disabled={busy === o.id}
                onClick={() => run(o.id, onApply)}
              >
                {busy === o.id ? "Applying..." : "Apply"}
              </Button>
            )}
          </li>
        ))}
      </ul>
    </Panel>
  );
}
