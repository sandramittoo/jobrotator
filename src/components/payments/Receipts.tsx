"use client";

import { Receipt as ReceiptIcon } from "lucide-react";
import { DownloadButton } from "@/components/files/DownloadButton";
import { FileButton, type ViewableFile } from "@/components/files/FileButton";
import { shortDate } from "@/lib/platform/format";
import { money, paymentLabel } from "@/lib/platform/payments";
import { receiptFile, type Receipt } from "@/lib/platform/remote";

/** What a receipt is called in the viewer and as a download. */
export function receiptAs(load: ViewableFile["load"], date?: string): ViewableFile {
  return { title: "Receipt", name: `Job Rotator receipt${date ? ` ${date.slice(0, 10)}` : ""}`, load };
}

/** What someone has paid for, newest first, each with its PDF. */
export function ReceiptList({ receipts }: { receipts: Receipt[] }) {
  return (
    <ul className="flex flex-col divide-y divide-line">
      {receipts.map((r) => {
        const file = { ...receiptAs(() => receiptFile(r.id), r.createdAt), title: `Receipt, ${shortDate(r.createdAt, true)}` };
        return (
          <li key={r.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3.5 first:pt-0 last:pb-0">
            <ReceiptIcon aria-hidden className="size-4 shrink-0 text-mute" />
            <span className="min-w-0 flex-1 basis-40">
              <span className="block font-medium text-fg">
                {paymentLabel(r.kind, r.planId)}
                {r.forName && ` for ${r.forName}`}
              </span>
              <span className="block text-sm text-mute">{shortDate(r.createdAt, true)}</span>
            </span>
            <span className="font-medium text-fg tabular-nums">
              {money(r.amountCents)} {r.currency}
            </span>
            <span className="flex gap-1 max-sm:w-full">
              <FileButton file={file}>View receipt</FileButton>
              <DownloadButton file={file} />
            </span>
          </li>
        );
      })}
    </ul>
  );
}
