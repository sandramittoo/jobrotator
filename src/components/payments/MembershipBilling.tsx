"use client";

import { CircleAlert, CircleCheck, Receipt } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { Panel, PanelTitle } from "@/components/platform/ui";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { shortDate } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { money, paymentLabel } from "@/lib/platform/payments";
import { payMembership, setRenewal, useCheckoutConfig, useMySubscription, type MySubscription } from "@/lib/platform/remote";
import type { MembershipId } from "@/lib/platform/types";
import { PayButton, StripeNote, TestModeNote } from "./PayButton";

/** A member's own billing: pay, see what is paid, stop or keep it renewing, and past receipts. */
export function MembershipBilling({ plan }: { plan: MembershipId }) {
  const config = useCheckoutConfig();
  const mine = useMySubscription();
  if (!mine.data || !config.data) {
    const failed = mine.error ?? config.error;
    return (
      <Panel>
        <PanelTitle>Payment</PanelTitle>
        {failed ? (
          <FormMessage status="error" message={failed instanceof Error ? failed.message : "Something went wrong. Please try again."} />
        ) : (
          <Skeleton className="h-20" />
        )}
      </Panel>
    );
  }

  const { subscription, receipts } = mine.data;
  const live = subscription?.live ? subscription : null;
  const price = getMembership(plan).price;

  return (
    <>
      <Panel>
        <PanelTitle>Payment</PanelTitle>
        {live ? (
          <Paid subscription={live} plan={plan} />
        ) : price === 0 ? (
          <p className="text-ink-soft">Your plan is free, so there is nothing to pay.</p>
        ) : !config.data.enabled ? (
          <p className="text-ink-soft">Card payments are not switched on yet, so there is nothing to pay for now.</p>
        ) : (
          <div className="flex flex-col gap-4">
            <p className="text-ink-soft">
              Your membership is not paid yet. It is ${price} a month by card, and you can cancel at any time. Paying never
              changes your place in line.
            </p>
            <div className="flex flex-wrap items-center gap-3">
              <PayButton checkout={() => payMembership()}>Pay ${price} a month</PayButton>
              <StripeNote />
            </div>
            {config.data.testMode && <TestModeNote />}
          </div>
        )}
      </Panel>
      {receipts.length > 0 && (
        <Panel>
          <PanelTitle>Receipts</PanelTitle>
          <ul className="flex flex-col divide-y divide-line">
            {receipts.map((r) => (
              <li key={r.id} className="flex items-center gap-3 py-3 first:pt-0 last:pb-0">
                <Receipt aria-hidden className="size-4 shrink-0 text-mute" />
                <span className="min-w-0 flex-1">
                  <span className="block font-medium text-fg">{paymentLabel("membership", r.planId)}</span>
                  <span className="block text-sm text-mute">{shortDate(r.createdAt, true)}</span>
                </span>
                <span className="font-medium text-fg tabular-nums">
                  {money(r.amountCents)} {r.currency}
                </span>
              </li>
            ))}
          </ul>
        </Panel>
      )}
    </>
  );
}

function Paid({ subscription: s, plan }: { subscription: NonNullable<MySubscription["subscription"]>; plan: MembershipId }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const until = s.currentPeriodEnd ? shortDate(s.currentPeriodEnd, true) : null;
  const failing = s.status === "past_due" || s.status === "unpaid";
  // Someone who moved to the free plan stopped paying on purpose, so there is nothing to keep.
  const canKeep = s.cancelAtPeriodEnd && getMembership(plan).price > 0;

  async function renew(on: boolean) {
    if (!on && !window.confirm(`Cancel your membership? ${until ? `It stays paid until ${until}, and you` : "You"} are not charged again.`)) return;
    setBusy(true);
    setError("");
    try {
      await setRenewal(on);
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div className="flex min-w-0 items-start gap-3">
          {failing ? (
            <CircleAlert aria-hidden className="mt-0.5 size-5 shrink-0 text-danger" />
          ) : (
            <CircleCheck aria-hidden className="mt-0.5 size-5 shrink-0 text-success" />
          )}
          <div>
            <p className="font-medium text-fg">
              {failing ? "Your last payment did not go through" : s.cancelAtPeriodEnd ? `Paid${until ? ` until ${until}` : ""}` : "Paid"}
            </p>
            <p className="text-sm text-ink-soft">
              {failing ? (
                <>
                  We will try your card again. You keep your place in line.{" "}
                  <Link href="/#contact" className="underline underline-offset-4">
                    Contact us to change your card
                  </Link>
                  .
                </>
              ) : s.cancelAtPeriodEnd ? (
                "It will not renew, and you are not charged again."
              ) : (
                `${money(s.monthlyCents)} a month${until ? `. Next payment ${until}` : ""}.`
              )}
            </p>
          </div>
        </div>
        {canKeep ? (
          <Button size="sm" disabled={busy} onClick={() => renew(true)}>
            Keep my membership
          </Button>
        ) : (
          !s.cancelAtPeriodEnd && (
            <Button size="sm" variant="outline" disabled={busy} onClick={() => renew(false)}>
              Cancel membership
            </Button>
          )
        )}
      </div>
      {error && <FormMessage status="error" message={error} />}
    </div>
  );
}
