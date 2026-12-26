"use client";

import { CircleAlert, CircleCheck, X } from "lucide-react";
import { useEffect, useRef, useSyncExternalStore } from "react";
import { cn } from "@/lib/format";
import { currentToasts, dismissToast, holdToasts, noToasts, releaseToasts, subscribeToasts } from "@/lib/toast";

/**
 * Where toasts show: under the header, clear of the bars pinned to the bottom
 * of forms. It is a popover, so it can sit above an open dialog: when one is
 * open, each new toast opens the popover again to put it back on top.
 */
export function Toaster() {
  const toasts = useSyncExternalStore(subscribeToasts, currentToasts, noToasts);
  const ref = useRef<HTMLDivElement>(null);
  const seen = useRef(0);
  const newest = toasts.at(-1);
  const newestId = newest?.id ?? 0;

  useEffect(() => {
    const el = ref.current;
    // A browser without popovers never hides it, so it still shows; only not above a dialog.
    if (!el?.showPopover) return;
    const arrived = newestId > seen.current;
    seen.current = Math.max(seen.current, newestId);
    const open = el.matches(":popover-open");
    if (open && (!newestId || (arrived && document.querySelector("dialog[open]")))) el.hidePopover();
    if (newestId && !el.matches(":popover-open")) el.showPopover();
  }, [newestId]);

  return (
    <>
      {/* Always in the page, so a screen reader hears each toast as it arrives. */}
      <p role="status" className="sr-only">
        {newest?.text}
      </p>
      <div
        ref={ref}
        popover="manual"
        role="region"
        aria-label="Notices"
        onPointerEnter={holdToasts}
        onPointerLeave={releaseToasts}
        onFocus={holdToasts}
        onBlur={releaseToasts}
        className="pointer-events-none fixed inset-x-0 top-[5.25rem] bottom-auto m-0 h-auto w-full max-w-none overflow-visible border-0 bg-transparent px-4 py-0"
      >
        <ul className="mx-auto flex w-full max-w-md flex-col items-center gap-2">
          {toasts.map((t) => (
            <li
              key={t.id}
              className={cn(
                "pointer-events-auto flex max-w-full animate-rise items-start gap-2.5 rounded-[0.875rem] py-2 pr-2 pl-3.5 text-sm font-medium text-paper shadow-pop",
                t.tone === "success" ? "bg-fg" : "bg-danger",
              )}
            >
              {t.tone === "success" ? (
                <CircleCheck aria-hidden className="mt-1.5 size-5 shrink-0 text-[#8fe0b0]" />
              ) : (
                <CircleAlert aria-hidden className="mt-1.5 size-5 shrink-0" />
              )}
              <span className="min-w-0 py-1">{t.text}</span>
              <button
                type="button"
                onClick={() => dismissToast(t.id)}
                aria-label="Dismiss"
                className="grid size-8 shrink-0 place-items-center rounded-full hover:bg-white/15"
              >
                <X aria-hidden className="size-4" />
              </button>
            </li>
          ))}
        </ul>
      </div>
    </>
  );
}
