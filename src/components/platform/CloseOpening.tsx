"use client";

import { X } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { useSave } from "@/lib/useSave";
import { ChoiceCards } from "./choices";

/**
 * Closing a role, saying what happens to everyone in it. When people have
 * said yes it asks whether they finish their work or it ends with the role.
 */
export function CloseOpening({
  title,
  booked,
  onClose,
}: {
  title: string;
  /** How many people have said yes. */
  booked: number;
  onClose: (endWork: boolean) => void | Promise<unknown>;
}) {
  const [open, setOpen] = useState(false);
  const [work, setWork] = useState<"keep" | "end">("keep");
  const { save, busy, error, setError } = useSave();
  const ends = booked > 0 && work === "end";
  const people = booked === 1 ? "The person who said yes" : `The ${booked} people who said yes`;

  function shut() {
    if (busy) return;
    setOpen(false);
    setError("");
  }

  return (
    <>
      <Button size="sm" variant="ghost" aria-haspopup="dialog" aria-label={`Close ${title}`} onClick={() => setOpen(true)}>
        <X aria-hidden className="size-3.5" />
        Close opening
      </Button>
      <Modal open={open} onClose={shut} title={`Close ${title}?`}>
        <div className="flex flex-col gap-5">
          <p className="text-ink-soft">
            It comes off the job board and stops being offered. Everyone still in line is free to be offered other work. You cannot open it again, but you can post it again.
          </p>
          {booked > 0 && (
            <ChoiceCards
              legend={`${people}:`}
              choices={[
                { value: "keep", label: booked === 1 ? "Finishes the work" : "Finish the work", hint: "Nothing changes for them" },
                { value: "end", label: "The work ends too", hint: "Today is the last day. Anything not started is called off" },
              ]}
              value={work}
              onChange={(v) => setWork(v as typeof work)}
            />
          )}
          {ends && <p className="text-sm text-ink-soft">We tell {booked === 1 ? "them" : "each of them"} by email now.</p>}
          {error && <FormMessage status="error" message={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="outline" onClick={shut} disabled={busy}>
              Keep it open
            </Button>
            <Button
              busy={busy}
              onClick={async () => {
                if (await save(() => onClose(ends), { done: `${title} is closed.` })) setOpen(false);
              }}
            >
              {busy ? "Closing..." : ends ? "Close it and end the work" : "Close it"}
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}
