"use client";

import { UserRoundX } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { dateRange } from "@/lib/platform/format";
import { useSave } from "@/lib/useSave";
import { ChoiceCards } from "./choices";

/**
 * The company's way out of work someone said yes to: end it today, call it off
 * before it starts, or say they never came. The next person in line is offered
 * what is left. Nothing shows when it ends today or is already over.
 */
export function EndWork({
  name,
  start,
  end,
  today,
  onEnd,
}: {
  name: string;
  start: string;
  end: string | null;
  today: string;
  onEnd: (notStarted: boolean) => void | Promise<unknown>;
}) {
  const [open, setOpen] = useState(false);
  const [how, setHow] = useState<"ends" | "no-show">("ends");
  const { save, busy, error, setError } = useSave();
  if (end && end < today) return null;

  const upcoming = start > today;
  // On its last day there is nothing left to end, but someone can still not have come.
  const lastDay = end === today;
  const noShow = !upcoming && (lastDay || how === "no-show");
  const label = upcoming ? "Call it off" : lastDay ? "They did not come" : "End their work";

  function shut() {
    if (busy) return;
    setOpen(false);
    setError("");
  }

  return (
    <>
      <Button size="sm" variant="ghost" aria-haspopup="dialog" aria-label={`${label}: ${name}`} onClick={() => setOpen(true)}>
        <UserRoundX aria-hidden className="size-3.5" />
        {label}
      </Button>
      <Modal open={open} onClose={shut} title={upcoming ? `Call off ${name}'s work?` : lastDay ? `Did ${name} not come?` : `End ${name}'s work`} description={dateRange(start, end)}>
        <div className="flex flex-col gap-5">
          {!upcoming && !lastDay && (
            <ChoiceCards
              legend="What happened?"
              choices={[
                { value: "ends", label: "Today is their last day", hint: "The time they worked stays on their record" },
                { value: "no-show", label: "They did not come", hint: "It does not go on their record" },
              ]}
              value={how}
              onChange={(v) => setHow(v as typeof how)}
            />
          )}
          <p className="text-ink-soft">
            {upcoming
              ? `We tell ${name} now and offer the work to the next person in line.`
              : noShow
                ? `We take ${name} off this role, tell them, and offer it to the next person in line.`
                : `We tell ${name} now and offer the rest of the work to the next person in line.`}
          </p>
          {error && <FormMessage status="error" message={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="outline" onClick={shut} disabled={busy}>
              Go back
            </Button>
            <Button
              busy={busy}
              onClick={async () => {
                const done = upcoming ? `Called off. We have told ${name}.` : noShow ? `${name} is off this role. We have told them.` : `Today is ${name}'s last day. We have told them.`;
                if (await save(() => onEnd(noShow), { done })) setOpen(false);
              }}
            >
              {busy ? "Saving..." : upcoming ? "Yes, call it off" : noShow ? "Yes, they did not come" : "Yes, end it today"}
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}
