"use client";

import { Handshake } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { Input, Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { ApiFailure } from "@/lib/apiClient";
import { buyoutSchema, issues } from "@/lib/platform/schemas";
import { platform, usePlatform } from "@/lib/platform/store";
import type { BuyoutStatus, Member } from "@/lib/platform/types";
import { toast } from "@/lib/toast";
import { Chip } from "./ui";

const STATUS_COPY = {
  offered: ["Buyout offered, waiting for an answer", "accent"],
  accepted: ["Hired permanently", "success"],
  paid: ["Hired permanently, startup money paid", "success"],
  declined: ["Chose to stay in the rotation", "outline"],
} as const;

/**
 * For employers, beside someone who said yes: buy out their Job Rotator
 * contract and hire them permanently. The buyout goes to the member as
 * startup money for the new job.
 */
export function BuyoutControl({
  member,
  employerId,
  openingId,
  role,
  label = "Hire permanently",
}: {
  member: Member;
  employerId: string;
  openingId: string | null;
  role: string;
  label?: string;
}) {
  const state = usePlatform();
  if (!state) return null;
  const existing = state.buyouts.find((b) => b.memberId === member.id && b.employerId === employerId && b.status !== "declined");
  return (
    <BuyoutControlView
      firstName={member.name.split(" ")[0]}
      status={existing?.status ?? null}
      hired={member.status === "hired"}
      label={label}
      onOffer={(amount, message) =>
        platform.offerBuyout({ memberId: member.id, employerId, openingId, role: cleanRole(role), amount, message })
      }
    />
  );
}

/** "Line cook (cover)" becomes "Line cook". */
export function cleanRole(role: string) {
  return role.replace(/\s*\(.*\)$/, "");
}

/**
 * The control itself, whichever store it saves to. `status` is the live
 * buyout between this employer and person, if any (a declined one does not
 * count, so another can be offered). `amount` is in dollars.
 */
export function BuyoutControlView({
  firstName,
  status,
  hired,
  label = "Hire permanently",
  onOffer,
}: {
  firstName: string;
  status: BuyoutStatus | null;
  hired: boolean;
  label?: string;
  onOffer: (amount: number, message: string) => void | Promise<unknown>;
}) {
  const [open, setOpen] = useState(false);
  const [amount, setAmount] = useState("1500");
  const [message, setMessage] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState("");
  const [busy, setBusy] = useState(false);

  if (status && status !== "declined") {
    const [text, tone] = STATUS_COPY[status];
    return <Chip tone={tone}>{text}</Chip>;
  }
  if (hired) return null;

  async function submit(e: FormEvent) {
    e.preventDefault();
    const parsed = buyoutSchema.safeParse({ amount: amount === "" ? undefined : Number(amount), message });
    if (!parsed.success) return setErrors(issues(parsed.error));
    setErrors({});
    setFailure("");
    setBusy(true);
    try {
      await onOffer(parsed.data.amount, parsed.data.message);
      setOpen(false);
      toast(`Your offer is with ${firstName}. We email you when they answer.`);
    } catch (err) {
      if (err instanceof ApiFailure && err.errors?.amount) setErrors({ amount: err.errors.amount });
      setFailure(err instanceof Error ? err.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  if (!open)
    return (
      <Button size="sm" variant="outline" onClick={() => setOpen(true)}>
        <Handshake aria-hidden className="size-3.5" />
        {label}
      </Button>
    );

  return (
    <form onSubmit={submit} noValidate className="mt-3 w-full animate-rise rounded-xl bg-surface p-4">
      <p className="font-medium text-fg">Hire {firstName} permanently</p>
      <p className="mt-1 text-sm text-ink-soft">
        Buy out their contract with Job Rotator. Every dollar is paid to them as startup money for the new job.
      </p>
      <div className="mt-3 grid gap-3 sm:grid-cols-[10rem_1fr]">
        <Input label="Buyout (CAD)" type="number" min={0} step={50} inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} error={errors.amount} />
        <Textarea label="A note to them" optional rows={2} value={message} onChange={(e) => setMessage(e.target.value)} className="min-h-12" />
      </div>
      {failure && (
        <div className="mt-3">
          <FormMessage status="error" message={failure} />
        </div>
      )}
      <div className="mt-3 flex gap-2">
        <Button type="submit" size="sm" busy={busy}>
          {busy ? "Sending..." : "Send the offer"}
        </Button>
        <Button size="sm" variant="ghost" disabled={busy} onClick={() => setOpen(false)}>
          Cancel
        </Button>
      </div>
    </form>
  );
}
