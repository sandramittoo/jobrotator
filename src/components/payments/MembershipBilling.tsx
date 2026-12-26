"use client";

import { CircleAlert, CircleCheck } from "lucide-react";
import { Panel, PanelTitle } from "@/components/platform/ui";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { shortDate } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { money } from "@/lib/platform/payments";
import { openCardPage, payMembership, setRenewal, useCheckoutConfig, useMySubscription, type MySubscription } from "@/lib/platform/remote";
import type { MembershipId } from "@/lib/platform/types";
import { useSave } from "@/lib/useSave";
import { PayButton, StripeNote, TestModeNote } from "./PayButton";
import { ReceiptList } from "./Receipts";

/** A member's own billing: pay, see what is paid, stop or keep it renewing, and past receipts. */
export function MembershipBilling({ plan, hired = false }: { plan: MembershipId; hired?: boolean }) {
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
          <Paid subscription={live} plan={plan} hired={hired} />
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
          <ReceiptList receipts={receipts} />
        </Panel>
      )}
    </>
  );
}

function Paid({ subscription: s, plan, hired }: { subscription: NonNullable<MySubscription["subscription"]>; plan: MembershipId; hired: boolean }) {
  const { save, busy, error } = useSave();
  const until = s.currentPeriodEnd ? shortDate(s.currentPeriodEnd, true) : null;
  const failing = s.status === "past_due" || s.status === "unpaid";
  // Someone who moved to the free plan stopped paying on purpose, so there is nothing to keep.
  const canKeep = s.cancelAtPeriodEnd && getMembership(plan).price > 0;

  async function renew(on: boolean) {
    if (!on && !window.confirm(`Cancel your membership? ${until ? `It stays paid until ${until}, and you` : "You"} are not charged again.`)) return;
    await save(() => setRenewal(on), {
      done: on ? "Your membership carries on as before." : "Your membership is cancelled. You are not charged again.",
    });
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
                "We will try your card again. Change it below if it has expired or been replaced. You keep your place in line."
              ) : s.cancelAtPeriodEnd ? (
                "It will not renew, and you are not charged again."
              ) : (
                `${money(s.monthlyCents)} a month${until ? `. Next payment ${until}` : ""}.`
              )}
            </p>
          </div>
        </div>
        {canKeep ? (
          <Button size="sm" busy={busy} onClick={() => renew(true)}>
            Keep my membership
          </Button>
        ) : (
          !s.cancelAtPeriodEnd && (
            <Button size="sm" variant="outline" busy={busy} onClick={() => renew(false)}>
              Cancel membership
            </Button>
          )
        )}
      </div>
      {!s.cancelAtPeriodEnd && (
        <div className="flex flex-wrap items-center gap-3">
          <PayButton size="sm" variant={failing ? "primary" : "outline"} checkout={openCardPage}>
            Change card
          </PayButton>
        </div>
      )}
      {hired && !s.cancelAtPeriodEnd && (
        <p className="rounded-xl bg-surface px-4 py-3 text-sm text-fg">
          You were hired permanently, so you are out of the lines, but your membership still renews each month. Cancel it if you no longer want it. You can come back at any time.
        </p>
      )}
      {error && <FormMessage status="error" message={error} />}
    </div>
  );
}
