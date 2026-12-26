"use client";

import { useSearchParams } from "next/navigation";
import useSWRImmutable from "swr/immutable";
import { apiFetch } from "@/lib/apiClient";
import type { CheckoutResult } from "@/lib/platform/payments";
import { refreshAfterPayment } from "@/lib/platform/remoteActions";

/** Asks once whether it was paid. If it was, what they bought shows up in the page's own data. */
async function check(path: string) {
  const result = await apiFetch<CheckoutResult>(path, { auth: false });
  if (result.paid) void refreshAfterPayment();
  return result;
}

/**
 * What Stripe sent someone back with, from the address of the page. Everything
 * that shows it shares one answer, so the notice and the page never disagree.
 */
export function useCheckoutReturn() {
  const params = useSearchParams();
  const checkout = params.get("checkout");
  const sessionId = params.get("session_id");
  const { data, error, isLoading } = useSWRImmutable<CheckoutResult, unknown>(
    checkout === "success" && sessionId ? `/v1/checkout/sessions/${encodeURIComponent(sessionId)}` : null,
    check,
    { shouldRetryOnError: false },
  );
  return { checkout, sessionId, result: data, error, checking: isLoading };
}
