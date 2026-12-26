"use client";

import { Megaphone } from "lucide-react";
import dynamic from "next/dynamic";
import { useState } from "react";
import { createPortal } from "react-dom";
import { Button } from "@/components/ui/Button";
import type { PlanId } from "@/lib/plans";

// The checkout modal only loads once someone opens it.
const AdvertiseModal = dynamic(() => import("./AdvertiseModal").then((m) => m.AdvertiseModal), {
  ssr: false,
});

export function AdvertiseButton({
  variant = "outline",
  className,
  label = "Advertise a role",
  size = "md",
  planId,
}: {
  variant?: "primary" | "outline" | "link";
  size?: "sm" | "md";
  className?: string;
  label?: string;
  /** The package picked when the dialog opens. */
  planId?: PlanId;
}) {
  const [open, setOpen] = useState(false);
  return (
    <>
      {variant === "link" ? (
        <button
          type="button"
          onClick={() => setOpen(true)}
          aria-haspopup="dialog"
          className={`font-medium text-ink underline decoration-line-strong underline-offset-4 transition-colors hover:decoration-ink ${className ?? ""}`}
        >
          {label}
        </button>
      ) : (
        <Button variant={variant} size={size} onClick={() => setOpen(true)} aria-haspopup="dialog" className={className}>
          <Megaphone aria-hidden className="size-4" />
          {label}
        </Button>
      )}
      {/* The link sits inside sentences, and a dialog is not allowed inside a paragraph, so it opens at the end of the page. */}
      {open && createPortal(<AdvertiseModal open={open} onClose={() => setOpen(false)} planId={planId} />, document.body)}
    </>
  );
}
