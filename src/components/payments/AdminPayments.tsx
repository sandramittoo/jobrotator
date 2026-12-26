"use client";

import { CreditCard, DollarSign, RefreshCw } from "lucide-react";
import { Chip, EmptyPanel, Panel, StatTile } from "@/components/platform/ui";
import { FileButton } from "@/components/files/FileButton";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { shortDate } from "@/lib/platform/format";
import { money, paymentLabel } from "@/lib/platform/payments";
import { receiptAsAdmin, useAdminPayments, useCheckoutConfig } from "@/lib/platform/remote";
import { receiptAs } from "./Receipts";

/** Admin: every payment the site has taken, newest first, and what memberships bring in each month. */
export function AdminPayments() {
  const { data, error } = useAdminPayments();
  const config = useCheckoutConfig().data;
  if (!data)
    return error ? (
      <FormMessage status="error" message={error instanceof Error ? error.message : "Something went wrong. Please try again."} />
    ) : (
      <Skeleton className="h-64" />
    );
  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-3">
        <StatTile tone="ink" icon={DollarSign} label="Taken in total" value={money(data.totalCents)} hint="Memberships, adverts and buyouts" />
        <StatTile icon={RefreshCw} label="Memberships each month" value={money(data.monthlyCents)} />
        <StatTile icon={CreditCard} label="Paying members" value={data.payingMembers} />
      </div>
      {config && (!config.enabled || config.testMode) && (
        <p className="text-sm text-ink-soft">
          {config.enabled
            ? "Payments are in test mode, so none of this is real money."
            : "Card payments are not switched on yet. They start once a Stripe key is added."}
        </p>
      )}
      {data.payments.length === 0 ? (
        <EmptyPanel icon={DollarSign} title="No payments yet" />
      ) : (
        <Panel className="overflow-x-auto p-0 sm:p-0">
          <table className="w-full min-w-[46rem] text-left text-sm">
            <thead className="border-b border-line text-xs text-mute">
              <tr>
                {["Date", "From", "For", "Amount", "Status", "Receipt"].map((h) => (
                  <th key={h} scope="col" className="px-5 py-3 font-medium">
                    {h}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {data.payments.map((p) => (
                <tr key={p.id}>
                  <td className="px-5 py-3.5 text-ink-soft">{shortDate(p.createdAt, true)}</td>
                  <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                    {p.who ?? "Visitor to the job board"}
                  </th>
                  <td className="px-5 py-3.5 text-ink-soft">{paymentLabel(p.kind, p.planId)}</td>
                  <td className="px-5 py-3.5 font-medium text-fg tabular-nums">
                    {money(p.amountCents)} {p.currency}
                  </td>
                  <td className="px-5 py-3.5">
                    <Chip tone={p.status === "paid" ? "success" : "outline"}>{p.status === "paid" ? "Paid" : "Not paid"}</Chip>
                  </td>
                  <td className="px-5 py-2">
                    {p.status === "paid" && (
                      <FileButton file={{ ...receiptAs(() => receiptAsAdmin(p.id), p.createdAt), title: `Receipt for ${p.who ?? "a visitor"}` }} />
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </Panel>
      )}
    </div>
  );
}
