"use client";

import { Pencil } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { Input, Select, Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { PAY_PERIODS, PAY_PERIOD_LABELS, type PayPeriod } from "@/data/jobs";
import { ApiFailure } from "@/lib/apiClient";
import type { CardOpening } from "@/lib/platform/remoteViews";
import { issues, openingSchema } from "@/lib/platform/schemas";
import type { Opening } from "@/lib/platform/types";
import { useSave } from "@/lib/useSave";
import { ChoiceCards } from "./choices";
import { TurnsNote } from "./TurnsNote";

/** What can change once a role is up. Who it is matched with stays: that decides who is in line. Pay in dollars. */
export type OpeningChanges = Pick<Opening, "title" | "summary" | "requirements" | "pay" | "start" | "end">;

/** Change a role that is still running, without closing it and starting the line again. */
export function EditOpening({ opening, onSave }: { opening: CardOpening; onSave: (changes: OpeningChanges) => void | Promise<unknown> }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="sm" variant="outline" aria-haspopup="dialog" aria-label={`Edit ${opening.title}`} onClick={() => setOpen(true)}>
        <Pencil aria-hidden className="size-3.5" />
        Edit
      </Button>
      <Modal open={open} onClose={() => setOpen(false)} title={`Edit ${opening.title}`} description="The people in line keep their places.">
        <EditForm opening={opening} onSave={onSave} onDone={() => setOpen(false)} />
      </Modal>
    </>
  );
}

function EditForm({
  opening,
  onSave,
  onDone,
}: {
  opening: CardOpening;
  onSave: (changes: OpeningChanges) => void | Promise<unknown>;
  onDone: () => void;
}) {
  const [d, setD] = useState({
    title: opening.title,
    summary: opening.summary,
    requirements: opening.requirements.join("\n"),
    paid: opening.pay ? "paid" : "volunteer",
    amount: opening.pay ? String(opening.pay.amount) : "",
    period: (opening.pay?.period ?? "hour") as PayPeriod,
    start: opening.start,
    end: opening.end ?? "",
  });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const { save, busy, error, setError } = useSave();
  const set = (patch: Partial<typeof d>) => setD((prev) => ({ ...prev, ...patch }));

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    const { posted: _posted, ...rest } = opening;
    void _posted;
    const parsed = openingSchema.safeParse({
      ...rest,
      employerId: "mine",
      title: d.title,
      summary: d.summary,
      requirements: d.requirements.split("\n").map((r) => r.trim()).filter(Boolean),
      pay: d.paid === "volunteer" ? null : { amount: Number(d.amount) || 0, period: d.period },
      start: d.start,
      end: opening.kind === "permanent" ? null : d.end || null,
    });
    setError("");
    if (!parsed.success) return setErrors(issues(parsed.error));
    setErrors({});
    const { title, summary, requirements, pay, start, end } = parsed.data;
    const saved = await save(
      async () => {
        try {
          await onSave({ title, summary, requirements, pay, start, end });
        } catch (err) {
          if (err instanceof ApiFailure && err.errors) setErrors(err.errors);
          throw err;
        }
      },
      { done: "Your changes are saved." },
    );
    if (saved) onDone();
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-5">
      <Input label="Job title" value={d.title} onChange={(e) => set({ title: e.target.value })} error={errors.title} />
      <Textarea label="About the work" rows={3} value={d.summary} onChange={(e) => set({ summary: e.target.value })} error={errors.summary} />
      <div className="grid gap-4 sm:grid-cols-2">
        <Input label="Start date" type="date" value={d.start} onChange={(e) => set({ start: e.target.value })} error={errors.start} />
        {opening.kind !== "permanent" && (
          <Input label="End date" type="date" value={d.end} min={d.start} onChange={(e) => set({ end: e.target.value })} error={errors.end} />
        )}
        {opening.rotation && (
          <TurnsNote
            start={d.start}
            end={opening.kind === "permanent" ? null : d.end}
            stintWeeks={opening.rotation.stintWeeks}
            groupSize={opening.rotation.groupSize}
            onEnd={(end) => {
              set({ end });
              setErrors((all) => ({ ...all, end: "" }));
            }}
          />
        )}
      </div>
      <ChoiceCards
        legend="Pay"
        choices={[
          { value: "paid", label: "Paid" },
          { value: "volunteer", label: "Volunteer", hint: "Unpaid, offered only to volunteers" },
        ]}
        value={d.paid}
        onChange={(v) => set({ paid: v as string })}
        error={d.paid === "volunteer" ? errors["pay.amount"] : undefined}
      />
      {d.paid === "paid" && (
        <div className="grid gap-4 sm:grid-cols-2">
          <Input
            label="Pay (CAD)"
            type="number"
            min={0}
            inputMode="decimal"
            value={d.amount}
            onChange={(e) => set({ amount: e.target.value })}
            error={errors["pay.amount"]}
            hint="We tell anyone already booked when you raise it."
          />
          <Select
            label="Paid by"
            value={d.period}
            onChange={(e) => set({ period: e.target.value as PayPeriod })}
            options={PAY_PERIODS.map((p) => ({ value: p, label: PAY_PERIOD_LABELS[p].option }))}
          />
        </div>
      )}
      <Textarea
        label="Other requirements"
        optional
        hint="One per line."
        rows={3}
        value={d.requirements}
        onChange={(e) => set({ requirements: e.target.value })}
        error={errors.requirements}
      />
      <p className="text-sm text-ink-soft">
        The field, location, certificates and group size decide who is in line, so they stay as they are. To change those, post a new opening.
      </p>
      {error && <FormMessage status="error" message={error} />}
      <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
        <Button variant="outline" onClick={onDone} disabled={busy}>
          Cancel
        </Button>
        <Button type="submit" busy={busy}>
          {busy ? "Saving..." : "Save changes"}
        </Button>
      </div>
    </form>
  );
}
