"use client";

import { LogOut } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { dateRange } from "@/lib/platform/format";
import type { MemberWork } from "@/lib/platform/remote";
import { useSave } from "@/lib/useSave";
import { ChoiceCards } from "./choices";

/** Ends work, or gives it up. `lastDay` comes back null when they never started. */
export type OnLeave = (openingId: string, input: { notStarted: boolean; reason: string }) => Promise<{ lastDay: string | null }>;

const REASON_MAX = 300;

/**
 * A member's way out of work they said yes to: finish today, or give it up
 * before it starts. On the first day both are possible, so it asks which.
 * Nothing shows when it ends today anyway.
 */
export function LeaveWork({ work, today, onLeave }: { work: MemberWork; today: string; onLeave: OnLeave }) {
  const [open, setOpen] = useState(false);
  const [how, setHow] = useState<"last-day" | "not-going">("last-day");
  const [reason, setReason] = useState("");
  const { save, busy, error, setError } = useSave();

  const firstDay = work.start === today;
  const endsToday = work.end === today;
  if (work.start < today && endsToday) return null;

  const asks = firstDay && !endsToday;
  const notGoing = work.start > today || (firstDay && (endsToday || how === "not-going"));
  const label = work.start > today || (firstDay && endsToday) ? "I can't make it" : work.rotation ? "End my stint" : "End this work";

  function close() {
    if (busy) return;
    setOpen(false);
    setError("");
  }

  async function leave() {
    const left = await save(() => onLeave(work.openingId, { notStarted: notGoing, reason }), {
      done: ({ lastDay }) =>
        lastDay ? `Today is your last day at ${work.employer}. We have told them.` : `You are no longer down for ${work.title}. We have told ${work.employer}.`,
    });
    if (left) setOpen(false);
  }

  return (
    <>
      <Button size="sm" variant="light" onClick={() => setOpen(true)} aria-haspopup="dialog" aria-label={`${label}: ${work.title} at ${work.employer}`}>
        {label}
      </Button>
      <Modal open={open} onClose={close} title={label} description={`${work.title} at ${work.employer}, ${dateRange(work.start, work.end)}`}>
        <div className="flex flex-col gap-5">
          {asks && (
            <ChoiceCards
              legend="It starts today. Which is it?"
              choices={[
                { value: "last-day", label: "Today is my last day", hint: "You are working today, and not after it" },
                { value: "not-going", label: "I am not going", hint: "You have not started and will not" },
              ]}
              value={how}
              onChange={(v) => setHow(v as typeof how)}
            />
          )}
          <p className="text-ink-soft">
            {notGoing
              ? `We tell ${work.employer} now and offer the work to the next person in line. It does not go on your record.`
              : `Today becomes your last day. We tell ${work.employer} now and offer the rest to the next person in line. You are free for other work from tomorrow, and the time you worked stays on your record.`}
          </p>
          <Textarea
            label="Why?"
            optional
            hint={`${work.employer} sees this.`}
            rows={3}
            maxLength={REASON_MAX}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          {error && <FormMessage status="error" message={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="outline" onClick={close} disabled={busy}>
              {notGoing ? "Keep the work" : "Keep working"}
            </Button>
            <Button onClick={leave} busy={busy}>
              <LogOut aria-hidden className="size-4" />
              {busy ? "Telling them..." : notGoing ? "Yes, give it up" : "Yes, end it today"}
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}
