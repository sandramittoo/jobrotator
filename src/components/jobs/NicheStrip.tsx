"use client";

import { LayoutGrid } from "lucide-react";
import { CATEGORIES, jobs, type Category } from "@/data/jobs";
import { cn } from "@/lib/format";
import { CategoryIcon } from "./CategoryIcon";

const COUNTS = Object.fromEntries(
  CATEGORIES.map((c) => [c, jobs.filter((j) => j.category === c).length]),
) as Record<Category, number>;

/**
 * Field chips: one tap filters the board to a field, tapping it again shows
 * every role. Replaces a separate category dropdown.
 */
export function NicheStrip({
  active,
  onPick,
  className,
}: {
  active: string;
  onPick: (category: string | null) => void;
  className?: string;
}) {
  return (
    <div role="group" aria-label="Filter by field" className={cn("relative flex gap-1.5 lg:gap-1", className)}>
      <Chip label="All" count={jobs.length} pressed={!active} onClick={() => onPick(null)}>
        <LayoutGrid aria-hidden className="size-4" />
      </Chip>
      {CATEGORIES.map((c) => (
        <Chip key={c} label={c} count={COUNTS[c]} pressed={active === c} onClick={() => onPick(active === c ? null : c)}>
          <CategoryIcon category={c} className="size-4" />
        </Chip>
      ))}
    </div>
  );
}

function Chip({
  label,
  count,
  pressed,
  onClick,
  children,
}: {
  label: string;
  count: number;
  pressed: boolean;
  onClick: () => void;
  children: React.ReactNode;
}) {
  return (
    <button
      type="button"
      aria-pressed={pressed}
      onClick={onClick}
      className={cn(
        "relative inline-flex h-10 shrink-0 items-center gap-2 rounded-xl border pr-4 pl-3 text-sm lg:gap-1.5 lg:pr-3 lg:pl-2.5 font-medium whitespace-nowrap transition-[background-color,border-color,color] duration-200",
        pressed ? "border-ink bg-ink text-paper" : "border-line bg-paper text-fg hover:border-ink hover:text-ink",
      )}
    >
      <span className={pressed ? "text-paper" : "text-ink"}>{children}</span>
      {label}
      <span className="sr-only">, {count} {count === 1 ? "role" : "roles"}</span>
    </button>
  );
}
