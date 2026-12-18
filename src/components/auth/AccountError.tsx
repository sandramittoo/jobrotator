"use client";

import { CircleAlert, RotateCcw } from "lucide-react";
import { Button } from "@/components/ui/Button";

/** Shown instead of routing when the API could not say whether the person has a profile. */
export function AccountError({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <div role="alert" className="flex flex-col gap-3 rounded-xl bg-[#fdecea] px-4 py-3.5 text-sm text-danger">
      <p className="flex items-start gap-2 font-medium">
        <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
        We could not check your account. {message}
      </p>
      <Button variant="outline" onClick={onRetry} className="self-start">
        <RotateCcw aria-hidden className="size-4" />
        Try again
      </Button>
    </div>
  );
}
