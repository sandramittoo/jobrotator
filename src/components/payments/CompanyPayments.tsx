"use client";

import { Handshake, Receipt as ReceiptIcon } from "lucide-react";
import type { ReactNode } from "react";
import { Chip, EmptyPanel, Panel, PanelTitle } from "@/components/platform/ui";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { useCheckoutConfig, useMyReceipts } from "@/lib/platform/remote";
import type { BuyoutStatus } from "@/lib/platform/types";
import { errorText, useSave } from "@/lib/useSave";
import { PayButton, StripeNote, TestModeNote } from "./PayButton";
import { ReceiptList } from "./Receipts";

/** A buyout the company asked for. The amount is in dollars; `pay` is set once they said yes and it is not paid. */
export type CompanyBuyout = {
  id: string;
  name: string;
  role: string;
  amount: number;
  status: BuyoutStatus;
  funded?: boolean;
  pay?: () => Promise<unknown>;
  /** Set while nobody has answered it: takes the offer back. */
  withdraw?: () => Promise<unknown>;
};

export const owed = (b: CompanyBuyout) => b.status === "accepted" && !b.funded;

const dollars = (n: number) => `$${n.toLocaleString("en-CA")}`;

/** The company's money: buyouts to pay, the rest of its buyouts, and `receipts`. */
export function CompanyPayments({ buyouts, onPeople, receipts }: { buyouts: CompanyBuyout[]; onPeople: () => void; receipts?: ReactNode }) {
  const toPay = buyouts.filter(owed);
  const others = buyouts.filter((b) => !owed(b));
  return (
    <div className="flex flex-col gap-4">
      {toPay.length > 0 && (
        <Panel>
          <PanelTitle>To pay</PanelTitle>
          <ul className="flex flex-col divide-y divide-line">
            {toPay.map((b) => (
              <li key={b.id} className="flex flex-wrap items-center gap-x-4 gap-y-3 py-4 first:pt-0 last:pb-0">
                <div className="min-w-0 flex-1 basis-60">
                  <p className="font-medium text-fg">
                    Buyout for {b.name}, {b.role}
                  </p>
                  <p className="text-sm text-ink-soft">
                    They said yes. The whole {dollars(b.amount)} goes to them as startup money for the job.
                  </p>
                </div>
                {b.pay ? (
                  <PayButton checkout={b.pay}>Pay {dollars(b.amount)}</PayButton>
                ) : (
                  <span className="text-right">
                    <span className="block font-display text-xl font-bold tabular-nums">{dollars(b.amount)}</span>
                    <span className="block text-sm text-mute">Our team will be in touch to take payment</span>
                  </span>
                )}
              </li>
            ))}
          </ul>
          {toPay.some((b) => b.pay) && <PayNotes />}
        </Panel>
      )}
      <Panel>
        <PanelTitle>Buyouts</PanelTitle>
        {others.length > 0 ? (
          <ul className="flex flex-col divide-y divide-line">
            {others.map((b) => (
              <li key={b.id} className="flex flex-wrap items-center gap-x-4 gap-y-1.5 py-3.5 first:pt-0 last:pb-0">
                <div className="min-w-0 flex-1 basis-40">
                  <p className="font-medium text-fg">{b.name}</p>
                  <p className="text-sm text-ink-soft">{b.role}</p>
                </div>
                <span className="font-medium text-fg tabular-nums">{dollars(b.amount)}</span>
                <Chip tone={b.status === "offered" ? "accent" : b.status === "declined" ? "outline" : "success"}>
                  {b.status === "offered" ? "Waiting for their answer" : b.status === "declined" ? "They said no" : b.status === "paid" ? "Paid to them" : "You paid, on its way to them"}
                </Chip>
                {b.withdraw && <Withdraw name={b.name} onWithdraw={b.withdraw} />}
              </li>
            ))}
          </ul>
        ) : toPay.length > 0 ? (
          <p className="text-ink-soft">Nothing else right now.</p>
        ) : (
          <EmptyPanel icon={Handshake} title="No buyouts yet">
            To hire someone who has worked for you permanently, buy out their contract. You pay it here once they say yes.
          </EmptyPanel>
        )}
        <p className="mt-5 text-sm text-ink-soft">
          Want to keep someone?{" "}
          <button type="button" onClick={onPeople} className="font-medium text-ink underline underline-offset-4">
            Request a buyout under Your people
          </button>
        </p>
      </Panel>
      {receipts}
    </div>
  );
}

function Withdraw({ name, onWithdraw }: { name: string; onWithdraw: () => Promise<unknown> }) {
  const { save, busy, error } = useSave();
  return (
    <>
      <Button
        size="sm"
        variant="outline"
        busy={busy}
        aria-label={`Withdraw the buyout offer to ${name}`}
        onClick={() => {
          if (window.confirm(`Withdraw your offer to ${name}? We tell them it is off.`)) void save(onWithdraw, { done: `Your offer to ${name} is withdrawn.` });
        }}
      >
        {busy ? "Withdrawing..." : "Withdraw"}
      </Button>
      {error && (
        <div className="basis-full">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </>
  );
}

function PayNotes() {
  const testMode = useCheckoutConfig().data?.testMode;
  return (
    <div className="mt-5 flex flex-col gap-4">
      <StripeNote />
      {testMode && <TestModeNote />}
    </div>
  );
}

/** API: everything the company has paid for on the site. */
export function CompanyReceipts() {
  const { data, error } = useMyReceipts();
  return (
    <Panel>
      <PanelTitle>Receipts</PanelTitle>
      {!data ? (
        error ? (
          <FormMessage status="error" message={errorText(error)} />
        ) : (
          <Skeleton className="h-20" />
        )
      ) : data.length === 0 ? (
        <p className="flex items-center gap-3 text-ink-soft">
          <ReceiptIcon aria-hidden className="size-4 shrink-0" />
          Featured adverts and buyouts you pay for show here, each with a receipt.
        </p>
      ) : (
        <ReceiptList receipts={data} />
      )}
    </Panel>
  );
}
