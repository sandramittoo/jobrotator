"use client";

import { Check, CircleAlert, CreditCard, FlaskConical, LoaderCircle, Lock } from "lucide-react";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { cn } from "@/lib/format";
import { CURRENCY, PLANS, type PlanId } from "@/lib/plans";

type Status =
  | { kind: "idle" }
  | { kind: "redirecting" }
  | { kind: "error"; message: string };

async function postJson<T>(url: string, body: unknown): Promise<T & { ok: boolean; message?: string }> {
  const res = await fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  return res.json();
}

export function AdvertiseModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Modal
      open={open}
      onClose={onClose}
      title="Advertise a role"
      description="Demo checkout in test mode. No real money is charged."
    >
      {open && <Checkout />}
    </Modal>
  );
}

function Checkout() {
  const [planId, setPlanId] = useState<PlanId>("featured");
  const [status, setStatus] = useState<Status>({ kind: "idle" });
  const plan = PLANS.find((p) => p.id === planId)!;

  async function payWithStripe() {
    setStatus({ kind: "redirecting" });
    try {
      const data = await postJson<{ url?: string }>("/api/checkout/stripe", { planId });
      if (!data.ok || !data.url) throw new Error(data.message);
      window.location.assign(data.url);
    } catch (error) {
      setStatus({ kind: "error", message: (error as Error).message || "Could not start checkout." });
    }
  }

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

      <div className="flex flex-col gap-3">
        <Button
          size="lg"
          onClick={payWithStripe}
          disabled={status.kind === "redirecting"}
          aria-busy={status.kind === "redirecting"}
          className="w-full"
        >
          {status.kind === "redirecting" ? (
            <LoaderCircle aria-hidden className="size-4 animate-spin" />
          ) : (
            <CreditCard aria-hidden className="size-4" />
          )}
          {status.kind === "redirecting" ? "Opening Stripe Checkout" : `Pay $${plan.price} + tax with card`}
        </Button>
        <p className="text-center text-xs text-mute">Sales tax is calculated by Stripe at checkout.</p>
      </div>

      <div aria-live="polite">
        {status.kind === "error" && (
          <p className="flex items-start gap-2 rounded-xl bg-[#fdecea] px-3.5 py-3 text-sm font-medium text-danger">
            <CircleAlert aria-hidden className="mt-px size-4 shrink-0" />
            {status.message}
          </p>
        )}
      </div>

      <div className="flex gap-3 rounded-xl bg-surface p-4 text-sm leading-relaxed text-ink-soft">
        <FlaskConical aria-hidden className="mt-0.5 size-4 shrink-0 text-fg" />
        <p>
          <strong className="font-medium text-fg">Test mode.</strong> For card, use{" "}
          <span className="font-mono text-fg">4242 4242 4242 4242</span> with any future date and any
          CVC.
          <span className="mt-1 flex items-center gap-1.5 text-mute">
            <Lock aria-hidden className="size-3" /> Card details are handled by Stripe, never by this site.
          </span>
        </p>
      </div>
    </div>
  );
}
