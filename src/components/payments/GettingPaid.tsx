"use client";

import { Banknote, CircleCheck, Hourglass, Landmark, Send } from "lucide-react";
import { useSearchParams } from "next/navigation";
import { useEffect, type ReactNode } from "react";
import { mutate } from "swr";
import { EmptyPanel, Panel, PanelTitle } from "@/components/platform/ui";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { shortDate } from "@/lib/platform/format";
import { openPayoutAccount, sendMyBuyout, useMyPayouts, type MyPayouts } from "@/lib/platform/remote";
import { errorText, useSave } from "@/lib/useSave";
import { useCheckout } from "./PayButton";

/** A buyout the member said yes to. The amount is in dollars. */
export type BuyoutMoney = {
  id: string;
  employer: string;
  role: string;
  amount: number;
  /** The company has paid it in. */
  fundedAt: string | null;
  paidAt: string | null;
  /** It went to the member's own bank account, rather than being paid by staff. */
  paidToAccount: boolean;
};

/** API: the member's bank account, and the buyout money that goes to it. */
export function GettingPaid({ buyouts }: { buyouts: BuyoutMoney[] }) {
  const payouts = useMyPayouts();
  const back = useSearchParams().get("payouts");

  // Just back from Stripe: what we had before they left is out of date.
  useEffect(() => {
    if (back) void mutate("/v1/me/payouts");
  }, [back]);

  if (!payouts.data)
    return payouts.error ? <FormMessage status="error" message={errorText(payouts.error)} /> : <Skeleton className="h-64" />;
  return <GettingPaidView payouts={payouts.data} buyouts={buyouts} linkExpired={back === "again"} />;
}

/** `payouts` is null in the demo, which has no bank to connect. */
export function GettingPaidView({
  payouts,
  buyouts,
  linkExpired = false,
}: {
  payouts: MyPayouts | null;
  buyouts: BuyoutMoney[];
  linkExpired?: boolean;
}) {
  const ready = !!payouts?.enabled && !!payouts.account?.ready;
  return (
    <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_24rem]">
      <Panel>
        <PanelTitle>Your startup money</PanelTitle>
        {buyouts.length === 0 ? (
          <EmptyPanel icon={Banknote} title="Nothing to pay out yet">
            When a company hires you for good, it buys out your contract and every dollar comes to you. It shows here, and you
            send it to your own bank account.
          </EmptyPanel>
        ) : (
          <ul className="flex flex-col divide-y divide-line">
            {buyouts.map((b) => (
              <Money key={b.id} buyout={b} canSend={!!payouts?.enabled} ready={ready} />
            ))}
          </ul>
        )}
        <p className="mt-5 text-sm text-mute">
          Pay for the work itself comes from the company you work for, not through Job Rotator.
        </p>
      </Panel>
      <BankAccount payouts={payouts} linkExpired={linkExpired} />
    </div>
  );
}

function Money({ buyout: b, canSend, ready }: { buyout: BuyoutMoney; canSend: boolean; ready: boolean }) {
  const { save, busy, error } = useSave();
  const amount = `$${b.amount.toLocaleString("en-CA")}`;
  const state = b.paidAt ? "paid" : b.fundedAt ? "ready" : "waiting";
  const Icon = state === "paid" ? CircleCheck : state === "ready" ? Banknote : Hourglass;
  const says =
    state === "paid"
      ? `${b.paidToAccount ? "Sent to your bank account" : "Paid to you"} on ${shortDate(b.paidAt!, true)}.`
      : state === "waiting"
        ? `Waiting for ${b.employer} to pay it in. We email you when it arrives.`
        : !canSend
          ? "It has arrived. Our team will be in touch to pay it to you."
          : ready
            ? "It has arrived and is ready to send to your bank account."
            : "It has arrived. Connect your bank account and you can send it there.";
  return (
    <li className="flex flex-wrap items-center gap-x-4 gap-y-3 py-4 first:pt-0 last:pb-0">
      <span className={`grid size-11 shrink-0 place-items-center rounded-full ${state === "paid" ? "bg-[#e6f4ec] text-success" : "bg-surface text-ink"}`}>
        <Icon aria-hidden className="size-5" />
      </span>
      <div className="min-w-0 flex-1 basis-52">
        <p className="font-medium text-fg">
          <span className="font-display text-xl font-bold tracking-[-0.02em] tabular-nums">{amount}</span> from {b.employer}
        </p>
        <p className="text-sm text-ink-soft">
          Hired as {b.role}. {says}
        </p>
      </div>
      {state === "ready" && canSend && (
        <Button
          size="sm"
          busy={busy}
          disabled={!ready}
          onClick={() => save(() => sendMyBuyout(b.id), { done: `${amount} is on its way to your bank account.` })}
        >
          <Send aria-hidden className="size-3.5" />
          {busy ? "Sending..." : "Send to my bank"}
        </Button>
      )}
      {error && (
        <div className="w-full">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </li>
  );
}

function BankAccount({ payouts, linkExpired }: { payouts: MyPayouts | null; linkExpired: boolean }) {
  const { busy, error, start } = useCheckout();
  const account = payouts?.account ?? null;
  const connect = (label: string, variant: "primary" | "outline" = "primary") => (
    <Button busy={busy} variant={variant} onClick={() => start(openPayoutAccount)}>
      <Landmark aria-hidden className="size-4" />
      {busy ? "Opening Stripe" : label}
    </Button>
  );

  let body: ReactNode;
  if (!payouts) body = <p className="text-ink-soft">This is a demo, so there is no bank account to connect.</p>;
  else if (!payouts.enabled)
    body = (
      <p className="text-ink-soft">
        Connecting a bank account is not switched on yet. Until it is, our team arranges your startup money with you directly.
      </p>
    );
  else if (!account)
    body = (
      <>
        <p className="text-ink-soft">Connect the account your startup money should go to. It takes a few minutes, and you do it once.</p>
        {connect("Connect a bank account")}
      </>
    );
  else if (account.ready)
    body = (
      <>
        <p className="flex items-start gap-3">
          <CircleCheck aria-hidden className="mt-0.5 size-5 shrink-0 text-success" />
          <span>
            <span className="block font-medium text-fg">{account.bank ?? "Your bank account"}</span>
            <span className="block text-sm text-ink-soft">{account.last4 ? `Ending in ${account.last4}, ready to be paid` : "Ready to be paid"}</span>
          </span>
        </p>
        {connect("Change or view it", "outline")}
      </>
    );
  else if (account.submitted)
    body = (
      <>
        <p className="flex items-start gap-3 text-ink-soft">
          <Hourglass aria-hidden className="mt-0.5 size-5 shrink-0 text-ink" />
          Stripe has your details and is checking them. You can send money here as soon as it is done.
        </p>
        {connect("See what Stripe needs", "outline")}
      </>
    );
  else
    body = (
      <>
        <p className="text-ink-soft">You have started, but Stripe still needs a few details before it can pay you.</p>
        {connect("Finish connecting")}
      </>
    );

  return (
    <Panel>
      <PanelTitle>Your bank account</PanelTitle>
      <div className="flex flex-col items-start gap-4">
        {linkExpired && !account?.ready && <FormMessage status="error" message="That Stripe page had expired. Open it again to carry on where you left off." />}
        {body}
        {error && <FormMessage status="error" message={error} />}
        {payouts?.enabled && (
          <p className="text-sm text-mute">
            Stripe asks for your bank details and keeps them. Job Rotator only sees the bank&apos;s name and the last four digits.
            {payouts.testMode && " This is test mode, so no real money moves."}
          </p>
        )}
      </div>
    </Panel>
  );
}
