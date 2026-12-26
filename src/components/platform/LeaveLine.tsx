"use client";

import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { useSave } from "@/lib/useSave";

/** A member telling us a role is not for them: out of its line, and not offered it unless they ask to join. */
export function LeaveLine({ title, employer, onLeave }: { title: string; employer: string; onLeave: () => void | Promise<unknown> }) {
  const [open, setOpen] = useState(false);
  const { save, busy, error, setError } = useSave();

  function shut() {
    if (busy) return;
    setOpen(false);
    setError("");
  }

  return (
    <>
      <button
        type="button"
        aria-haspopup="dialog"
        aria-label={`Not interested in ${title} at ${employer}`}
        onClick={() => setOpen(true)}
        className="text-sm font-medium text-ink-soft underline decoration-line-strong underline-offset-4 hover:text-fg hover:decoration-ink"
      >
        Not interested
      </button>
      <Modal open={open} onClose={shut} title="Leave this line?" description={`${title} at ${employer}`}>
        <div className="flex flex-col gap-5">
          <p className="text-ink-soft">We will not offer you this role. Your place in every other line stays the same. If you change your mind, ask to join it again.</p>
          {error && <FormMessage status="error" message={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="outline" onClick={shut} disabled={busy}>
              Stay in line
            </Button>
            <Button
              busy={busy}
              onClick={async () => {
                if (await save(onLeave, { done: `You have left the line for ${title}.` })) setOpen(false);
              }}
            >
              {busy ? "Leaving..." : "Leave this line"}
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}
