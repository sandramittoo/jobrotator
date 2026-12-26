import { LoaderCircle } from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "@/lib/format";

/** One setting that is on or off and saves as soon as it is pressed. */
export function Switch({
  label,
  hint,
  checked,
  onChange,
  busy = false,
}: {
  label: string;
  hint?: ReactNode;
  checked: boolean;
  onChange: (on: boolean) => void;
  busy?: boolean;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-busy={busy || undefined}
      disabled={busy}
      onClick={() => onChange(!checked)}
      className="group flex w-full items-start gap-3 text-left"
    >
      <span
        aria-hidden
        className={cn(
          "relative mt-0.5 h-6 w-10 shrink-0 rounded-full transition-colors",
          checked ? "bg-ink" : "bg-line-strong group-hover:bg-mute",
        )}
      >
        <span
          className={cn(
            "absolute top-0.5 left-0.5 grid size-5 place-items-center rounded-full bg-paper text-ink shadow-soft transition-transform",
            checked && "translate-x-4",
          )}
        >
          {busy && <LoaderCircle className="size-3.5 animate-spin" />}
        </span>
      </span>
      <span className="min-w-0">
        <span className="block font-medium text-fg">{label}</span>
        {hint && <span className="block text-sm text-ink-soft">{hint}</span>}
      </span>
    </button>
  );
}
