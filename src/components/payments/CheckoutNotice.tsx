"use client";

import { CircleAlert, CircleCheck, LoaderCircle, X } from "lucide-react";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState } from "react";
import { apiFetch } from "@/lib/apiClient";

type Result = { state: "checking" } | { state: "paid"; amount: number; currency: string } | { state: "failed" };

/**
 * Shown after Stripe Checkout sends someone back. The session is confirmed on
 * the server before we say the payment went through.
 */
export function CheckoutNotice() {
  const params = useSearchParams();
  const router = useRouter();
  const pathname = usePathname();
  const checkout = params.get("checkout");
  const sessionId = params.get("session_id");
  const [result, setResult] = useState<{ id: string; value: Result } | null>(null);

  useEffect(() => {
    if (checkout !== "success" || !sessionId) return;
    let cancelled = false;
    apiFetch<{ paid: boolean; amountCents: number; currency: string }>(
      `/v1/checkout/sessions/${encodeURIComponent(sessionId)}`,
      { auth: false },
    )
      .then((data) => {
        if (cancelled) return;
        setResult({
          id: sessionId,
          value: data.paid ? { state: "paid", amount: data.amountCents / 100, currency: data.currency } : { state: "failed" },
        });
      })
      .catch(() => !cancelled && setResult({ id: sessionId, value: { state: "failed" } }));
    return () => {
      cancelled = true;
    };
  }, [checkout, sessionId]);

  if (!checkout) return null;

  const value: Result =
    checkout === "cancelled"
      ? { state: "failed" }
      : result && result.id === sessionId
        ? result.value
        : { state: "checking" };

  function dismiss() {
    router.replace(pathname, { scroll: false });
  }

  return (
    <div className="pointer-events-none fixed inset-x-0 bottom-5 z-50 flex justify-center px-4">
      <div
        role="status"
        className="pointer-events-auto flex max-w-md animate-rise items-center gap-3 rounded-full bg-ink py-2 pr-2 pl-4 text-sm text-paper shadow-pop"
      >
        {value.state === "checking" && <LoaderCircle aria-hidden className="size-4 shrink-0 animate-spin" />}
        {value.state === "paid" && <CircleCheck aria-hidden className="size-4 shrink-0 animate-pop" />}
        {value.state === "failed" && <CircleAlert aria-hidden className="size-4 shrink-0" />}
        <span>
          {value.state === "checking" && "Confirming your payment with Stripe"}
          {value.state === "paid" &&
            `Payment confirmed: $${value.amount.toFixed(2)} ${value.currency} (test mode).`}
          {value.state === "failed" &&
            (checkout === "cancelled" ? "Checkout cancelled. You have not been charged." : "We could not confirm that payment.")}
        </span>
        <button
          type="button"
          onClick={dismiss}
          aria-label="Dismiss"
          className="grid size-8 shrink-0 place-items-center rounded-full hover:bg-white/10"
        >
          <X aria-hidden className="size-4" />
        </button>
      </div>
    </div>
  );
}
