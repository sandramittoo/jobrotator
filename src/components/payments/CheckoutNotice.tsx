"use client";

import { CircleAlert, CircleCheck, LoaderCircle, Receipt as ReceiptIcon, X } from "lucide-react";
import { usePathname, useRouter } from "next/navigation";
import { FileButton } from "@/components/files/FileButton";
import { ApiFailure } from "@/lib/apiClient";
import { paidMessage } from "@/lib/platform/payments";
import { sessionReceipt } from "@/lib/platform/remoteActions";
import { receiptAs } from "./Receipts";
import { useCheckoutReturn } from "./useCheckoutReturn";

type Result = { state: "checking" } | { state: "paid"; text: string } | { state: "failed"; text: string };

const NOT_PAID = "That payment did not go through, so you have not been charged.";
const UNKNOWN = "We could not check that payment just now. Refresh this page to try again. You will not be charged twice.";
const NOT_FOUND = "We could not find that payment. If you did pay, send us a message and we will look into it.";

/**
 * Shown on whichever page Stripe sends someone back to. The API asks Stripe
 * about the session before we say it is paid, and records it, so what they
 * bought is there when the page's own data refreshes.
 */
export function CheckoutNotice() {
  const router = useRouter();
  const pathname = usePathname();
  const { checkout, sessionId, result, error } = useCheckoutReturn();

  if (checkout !== "success" && checkout !== "cancelled") return null;

  let value: Result = { state: "checking" };
  if (checkout === "cancelled") value = { state: "failed", text: "Payment cancelled. You have not been charged." };
  else if (result) value = result.paid ? { state: "paid", text: paidMessage(result) } : { state: "failed", text: NOT_PAID };
  // A made-up or expired link will not get better with a refresh.
  else if (error) value = { state: "failed", text: error instanceof ApiFailure && error.status === 404 ? NOT_FOUND : UNKNOWN };
  else if (!sessionId) value = { state: "failed", text: UNKNOWN };

  return (
    <div className="pointer-events-none fixed inset-x-0 bottom-5 z-50 flex justify-center px-4">
      <div
        role="status"
        className="pointer-events-auto flex max-w-lg animate-rise items-center gap-3 rounded-[1rem] bg-ink py-2 pr-2 pl-4 text-sm text-paper shadow-pop"
      >
        {value.state === "checking" && <LoaderCircle aria-hidden className="size-4 shrink-0 animate-spin" />}
        {value.state === "paid" && <CircleCheck aria-hidden className="size-4 shrink-0 animate-pop" />}
        {value.state === "failed" && <CircleAlert aria-hidden className="size-4 shrink-0" />}
        <span className="py-1">
          {value.state === "checking" ? "Confirming your payment" : value.text}
          {value.state === "paid" && sessionId && (
            <FileButton
              file={receiptAs(() => sessionReceipt(sessionId), new Date().toLocaleDateString("en-CA"))}
              render={(open) => (
                <button type="button" aria-haspopup="dialog" onClick={open} className="mt-1 flex items-center gap-1.5 font-medium underline underline-offset-4">
                  <ReceiptIcon aria-hidden className="size-3.5" />
                  View receipt
                </button>
              )}
            />
          )}
        </span>
        <button
          type="button"
          onClick={() => router.replace(pathname, { scroll: false })}
          aria-label="Dismiss"
          className="grid size-8 shrink-0 place-items-center rounded-full hover:bg-white/10"
        >
          <X aria-hidden className="size-4" />
        </button>
      </div>
    </div>
  );
}
