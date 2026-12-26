"use client";

import { Check } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { FormMessage } from "@/components/ui/FormMessage";
import { Modal } from "@/components/ui/dialog";
import { cn } from "@/lib/format";
import { buyAdvert, useCheckoutConfig } from "@/lib/platform/remote";
import { CURRENCY, PLANS, type PlanId } from "@/lib/plans";
import { PayButton, StripeNote, TestModeNote } from "./PayButton";

export function AdvertiseModal({ open, onClose, planId }: { open: boolean; onClose: () => void; planId?: PlanId }) {
  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Advertise a role"
      description="Pay for a listing on the job board, and we will email you to set it up."
    >
      {open && <Checkout initial={planId ?? "featured"} />}
    </Modal>
  );
}

function Checkout({ initial }: { initial: PlanId }) {
  const [planId, setPlanId] = useState<PlanId>(initial);
  const config = useCheckoutConfig().data;
  const plan = PLANS.find((p) => p.id === planId)!;

  return (
    <div className="flex flex-col gap-6">
      <fieldset>
        <legend className="text-sm font-medium">Choose a package</legend>
        <div className="mt-3 grid gap-3 sm:grid-cols-2">
          {PLANS.map((p) => {
            const picked = p.id === planId;
            return (
              <label
                key={p.id}
                className={cn(
                  "relative flex cursor-pointer flex-col rounded-xl border p-4 transition-[border-color,background-color] duration-200 has-[:focus-visible]:ring-4 has-[:focus-visible]:ring-ink/10",
                  picked ? "border-ink bg-tint" : "border-line hover:border-line-strong",
                )}
              >
                <input
                  type="radio"
                  name="plan"
                  value={p.id}
                  checked={picked}
                  onChange={() => setPlanId(p.id)}
                  className="sr-only"
                />
                <span className="flex items-start justify-between gap-3">
                  <span className="font-medium">{p.name}</span>
                  <span
                    aria-hidden
                    className={cn(
                      "grid size-5 place-items-center rounded-full border transition-colors",
                      picked ? "border-ink bg-ink text-paper" : "border-line-strong",
                    )}
                  >
                    {picked && <Check className="size-3" />}
                  </span>
                </span>
                <span className="mt-2 font-display text-3xl font-bold tracking-[-0.04em]">
                  ${p.price}
                  <span className="ml-1 text-sm font-normal tracking-normal text-ink-soft">{CURRENCY}</span>
                </span>
                <span className="mt-1 text-sm text-ink-soft">{p.blurb}</span>
                <ul className="mt-3 space-y-1 text-sm">
                  {p.features.map((f) => (
                    <li key={f} className="flex items-center gap-2">
                      <Check aria-hidden className="size-3.5 text-ink-soft" />
                      {f}
                    </li>
                  ))}
                </ul>
              </label>
            );
          })}
        </div>
      </fieldset>

      {config?.enabled === false ? (
        <FormMessage status="error" message="Card payments are not switched on yet. Send us a message and we will set up your listing." />
      ) : (
        <div className="flex flex-col items-center gap-3">
          <PayButton size="lg" className="w-full" checkout={() => buyAdvert(planId)}>
            Pay ${plan.price} with card
          </PayButton>
          <StripeNote />
        </div>
      )}

      {config?.testMode && <TestModeNote />}

      <p className="text-sm text-ink-soft">
        Already registered your company? Posting is free, and you can feature an opening from{" "}
        <Link href="/hire" className="font-medium text-ink underline underline-offset-4">
          your hiring dashboard
        </Link>
        .
      </p>
    </div>
  );
}
