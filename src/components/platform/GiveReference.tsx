"use client";

import { Award } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { useSave } from "@/lib/useSave";
import { Chip } from "./ui";

/** A company vouching for someone who worked for it. It shows on the member's record and card, and cannot be taken back. */
export function GiveReference({
  name,
  role,
  employer,
  given,
  onGive,
}: {
  name: string;
  role: string;
  employer: string;
  given: boolean;
  onGive: () => void | Promise<unknown>;
}) {
  const [open, setOpen] = useState(false);
  const { save, busy, error, setError } = useSave();
  if (given)
    return (
      <Chip tone="success">
        <Award aria-hidden className="size-3.5" />
        Reference given
      </Chip>
    );

  function shut() {
    if (busy) return;
    setOpen(false);
    setError("");
  }

  return (
    <>
      <Button size="sm" variant="outline" aria-haspopup="dialog" aria-label={`Give ${name} a reference`} onClick={() => setOpen(true)}>
        <Award aria-hidden className="size-3.5" />
        Give a reference
      </Button>
      <Modal open={open} onClose={shut} title={`Vouch for ${name}?`} description={`${role} at ${employer}`}>
        <div className="flex flex-col gap-5">
          <p className="text-ink-soft">
            Their record and their member card will say that {employer} vouches for their work here. We tell them now. A reference cannot be taken back.
          </p>
          {error && <FormMessage status="error" message={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="outline" onClick={shut} disabled={busy}>
              Not now
            </Button>
            <Button
              busy={busy}
              onClick={async () => {
                if (await save(onGive, { done: `${name} has your reference.` })) setOpen(false);
              }}
            >
              {busy ? "Saving..." : "Yes, give a reference"}
            </Button>
          </div>
        </div>
      </Modal>
    </>
  );
}
