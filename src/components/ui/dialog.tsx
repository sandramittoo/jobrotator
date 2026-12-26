"use client";

import { X } from "lucide-react";
import { useEffect, useId, useRef, type ReactNode } from "react";
import { cn } from "@/lib/format";
import { useFocusTrap } from "@/lib/hooks";

/**
 * Native <dialog> wiring shared by Modal and Sheet: showModal() makes the
 * page inert, the trap keeps Tab inside, Escape and backdrop clicks close it,
 * the page behind stops scrolling, and focus returns to the trigger.
 */
let scrollLocks = 0;

function lockScroll() {
  if (scrollLocks++ === 0) document.documentElement.style.overflow = "hidden";
}

function unlockScroll() {
  scrollLocks = Math.max(0, scrollLocks - 1);
  if (scrollLocks === 0) document.documentElement.style.overflow = "";
}

function useDialog(open: boolean, onClose: () => void) {
  const ref = useRef<HTMLDialogElement>(null);
  const returnTo = useRef<HTMLElement | null>(null);

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog || !open) return;
    returnTo.current = document.activeElement as HTMLElement | null;
    if (!dialog.open) dialog.showModal();
    lockScroll();
    return () => {
      if (dialog.open) dialog.close();
      unlockScroll();
      if (returnTo.current?.isConnected) returnTo.current.focus();
      returnTo.current = null;
    };
  }, [open]);

  useFocusTrap(ref, open);

  return {
    ref,
    onCancel: (e: React.SyntheticEvent) => {
      e.preventDefault();
      onClose();
    },
    onClick: (e: React.MouseEvent<HTMLDialogElement>) => {
      if (e.target === e.currentTarget) onClose();
    },
  };
}

type DialogProps = {
  open: boolean;
  onClose: () => void;
  title: string;
  /** Short line under the title. */
  description?: string;
  children: ReactNode;
  className?: string;
};

type ModalProps = DialogProps & {
  /** Buttons beside Close. */
  actions?: ReactNode;
  /** The content fills the window edge to edge and does its own scrolling. */
  fill?: boolean;
};

function CloseButton({ onClose }: { onClose: () => void }) {
  return (
    <button
      type="button"
      onClick={onClose}
      aria-label="Close"
      className="grid size-10 shrink-0 place-items-center rounded-full border border-line text-fg transition-colors hover:border-ink"
    >
      <X aria-hidden className="size-[18px]" />
    </button>
  );
}

export function Modal({ open, onClose, title, description, children, className, actions, fill = false }: ModalProps) {
  const { ref, onCancel, onClick } = useDialog(open, onClose);
  const titleId = useId();
  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onCancel={onCancel}
      onClick={onClick}
      className={cn(
        "text-left m-auto max-h-[min(92dvh,56rem)] w-[min(100%-1.5rem,38rem)] max-w-none overflow-hidden rounded-[1rem] bg-paper p-0 text-fg shadow-pop open:animate-rise",
        className,
      )}
    >
      {open && (
        <div className={cn("flex flex-col", fill ? "h-full" : "max-h-[inherit]")}>
          <header
            className={cn(
              "flex justify-between gap-4 border-b border-line",
              fill ? "items-center px-4 py-3 sm:px-6" : "items-start px-6 pt-6 pb-5 sm:px-8",
            )}
          >
            <div className="min-w-0">
              <h2 id={titleId} className={cn("font-display font-bold tracking-[-0.03em]", fill ? "truncate text-lg" : "text-2xl")}>
                {title}
              </h2>
              {description && <p className={cn("text-sm text-ink-soft", fill ? "truncate" : "mt-1")}>{description}</p>}
            </div>
            <div className="flex shrink-0 items-center gap-2">
              {actions}
              <CloseButton onClose={onClose} />
            </div>
          </header>
          <div className={fill ? "min-h-0 flex-1" : "overflow-y-auto overscroll-contain px-6 py-6 sm:px-8"}>{children}</div>
        </div>
      )}
    </dialog>
  );
}

export function Sheet({
  open,
  onClose,
  title,
  hideTitle,
  side = "bottom",
  children,
  className,
  contentKey,
}: DialogProps & {
  /** bottom: full screen; panel: a bottom sheet sized to its content; right: side drawer */
  side?: "bottom" | "panel" | "right";
  hideTitle?: boolean;
  /** Changing this remounts the scroll area, so new content starts at the top. */
  contentKey?: string;
}) {
  const { ref, onCancel, onClick } = useDialog(open, onClose);
  const titleId = useId();
  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onCancel={onCancel}
      onClick={onClick}
      className={cn(
        "m-0 max-w-none overflow-hidden bg-paper p-0 text-fg",
        side === "bottom" && "h-dvh max-h-none w-full open:animate-sheet-up",
        side === "panel" && "top-auto bottom-0 h-auto max-h-[88dvh] w-full rounded-t-[1.5rem] open:animate-sheet-up",
        side === "right" && "ml-auto h-dvh max-h-none w-[min(100%,22rem)] rounded-l-[1.5rem] open:animate-sheet-right",
        className,
      )}
    >
      {open && (
        <div className={cn("flex flex-col", side === "panel" ? "max-h-[88dvh]" : "h-full")}>
          <header className="flex items-center justify-between gap-4 border-b border-line bg-paper/95 px-5 py-4">
            <h2
              id={titleId}
              className={cn("font-display text-lg font-bold tracking-[-0.03em]", hideTitle && "sr-only")}
            >
              {title}
            </h2>
            <CloseButton onClose={onClose} />
          </header>
          <div key={contentKey} className="flex-1 overflow-y-auto overscroll-contain">
            {children}
          </div>
        </div>
      )}
    </dialog>
  );
}
