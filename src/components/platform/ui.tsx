"use client";

import { ArrowRight, type LucideIcon } from "lucide-react";
import { useSearchParams } from "next/navigation";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { cn } from "@/lib/format";
import { WORK_KIND_LABELS, type OpeningStatus, type QueueState, type WorkKind } from "@/lib/platform/types";

export function Panel({ className, children }: { className?: string; children: ReactNode }) {
  return <div className={cn("rounded-[1rem] border border-line bg-paper p-5 sm:p-7", className)}>{children}</div>;
}

export function PanelTitle({ children, action, id }: { children: ReactNode; action?: ReactNode; id?: string }) {
  return (
    <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
      <h2 id={id} className="font-display text-xl font-bold tracking-[-0.03em] sm:text-2xl">
        {children}
      </h2>
      {action}
    </div>
  );
}

export function StatTile({
  label,
  value,
  hint,
  icon: Icon,
  tone = "light",
}: {
  label: string;
  value: ReactNode;
  hint?: string;
  icon?: LucideIcon;
  tone?: "light" | "ink";
}) {
  return (
    <div
      className={cn(
        "flex flex-col gap-3 rounded-[0.875rem] p-5",
        tone === "ink" ? "on-ink bg-ink text-paper" : "bg-surface text-fg",
      )}
    >
      <div className="flex items-center justify-between gap-2">
        <p className={cn("text-sm font-medium", tone === "ink" ? "text-white/80" : "text-ink-soft")}>{label}</p>
        {Icon && <Icon aria-hidden className={cn("size-4", tone === "ink" ? "text-white/80" : "text-ink-soft")} />}
      </div>
      <p className="font-display text-3xl font-bold tracking-[-0.04em] tabular-nums">{value}</p>
      {hint && <p className={cn("text-sm", tone === "ink" ? "text-white/75" : "text-mute")}>{hint}</p>}
    </div>
  );
}

const CHIP_TONES = {
  neutral: "bg-surface text-ink-soft",
  ink: "bg-ink text-paper",
  accent: "bg-accent-soft text-accent-deep",
  success: "bg-[#e6f4ec] text-success",
  danger: "bg-[#fdecea] text-danger",
  outline: "border border-line-strong text-ink-soft",
} as const;

export function Chip({
  tone = "neutral",
  className,
  children,
}: {
  tone?: keyof typeof CHIP_TONES;
  className?: string;
  children: ReactNode;
}) {
  return (
    <span
      className={cn(
        "inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-medium whitespace-nowrap",
        CHIP_TONES[tone],
        className,
      )}
    >
      {children}
    </span>
  );
}

export function KindChip({ kind }: { kind: WorkKind }) {
  return <Chip tone={kind === "cover" ? "accent" : "outline"}>{WORK_KIND_LABELS[kind].label}</Chip>;
}

export const QUEUE_STATE_LABELS: Record<QueueState, string> = {
  waiting: "In line",
  offered: "Offer out",
  accepted: "Said yes",
  declined: "Said no",
  expired: "No answer",
  skipped: "Passed over",
};

export function QueueStateChip({ state }: { state: QueueState }) {
  const tone =
    state === "accepted" ? "success" : state === "offered" ? "accent" : state === "waiting" ? "neutral" : "outline";
  return <Chip tone={tone}>{QUEUE_STATE_LABELS[state]}</Chip>;
}

export function OpeningStatusChip({ status }: { status: OpeningStatus }) {
  const map: Record<OpeningStatus, [string, keyof typeof CHIP_TONES]> = {
    open: ["Rotating", "ink"],
    filled: ["Filled", "success"],
    paused: ["Paused", "outline"],
    closed: ["Closed", "outline"],
  };
  const [label, tone] = map[status];
  return <Chip tone={tone}>{label}</Chip>;
}

/** An empty list: an icon in a circle, or a spot illustration when `art` is given. */
export function EmptyPanel({
  icon: Icon,
  art,
  title,
  children,
}: {
  icon: LucideIcon;
  art?: ReactNode;
  title: string;
  children?: ReactNode;
}) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-[1rem] border border-dashed border-line-strong px-6 py-12 text-center">
      {art ?? (
        <span className="grid size-12 place-items-center rounded-full bg-surface text-fg">
          <Icon aria-hidden className="size-5" />
        </span>
      )}
      <p className="font-display text-lg font-bold tracking-[-0.02em]">{title}</p>
      {children && <div className="max-w-sm text-ink-soft">{children}</div>}
    </div>
  );
}

const TABS_ID = "dashboard-tabs";

/** Brings a dashboard's tabs up the screen, for shortcuts in the card at the top. On a phone the tab they open sits well below it. */
export function revealTabs() {
  setTimeout(() => document.getElementById(TABS_ID)?.scrollIntoView({ behavior: "smooth", block: "start" }), 80);
}

/**
 * The open tab, starting from ?tab= in the address when it names one, so an
 * email or a payment can lead straight to it.
 */
export function useTab<T extends string>(ids: readonly T[], first: T, forced: T | null = null) {
  const named = useSearchParams().get("tab");
  const asked = forced ?? ids.find((id) => id === named) ?? null;
  const [at, setAt] = useState({ asked, tab: asked ?? first });
  // A new address moves to its tab; dropping ?tab= leaves the one that is open.
  if (asked !== at.asked) setAt({ asked, tab: asked ?? at.tab });
  const setTab = (tab: T) => setAt({ asked, tab });
  return [at.tab, setTab] as const;
}

/** A row of tab buttons. Keeps state in the parent; arrow keys move between tabs. */
export function Tabs<T extends string>({
  tabs,
  value,
  onChange,
  label,
}: {
  tabs: { id: T; label: string; count?: number }[];
  value: T;
  onChange: (id: T) => void;
  label: string;
}) {
  const list = useRef<HTMLDivElement>(null);
  // On a phone the row scrolls sideways, and a link can open a tab that is out of sight.
  useEffect(() => {
    const row = list.current;
    const on = row?.querySelector<HTMLElement>(`[data-tab="${value}"]`);
    if (!row || !on) return;
    row.scrollLeft += on.getBoundingClientRect().left - row.getBoundingClientRect().left - (row.clientWidth - on.offsetWidth) / 2;
  }, [value]);
  return (
    <div
      ref={list}
      id={TABS_ID}
      role="tablist"
      aria-label={label}
      className="flex max-w-full scroll-mt-28 gap-0.5 overflow-x-auto rounded-xl border border-line bg-surface/80 p-1 [scrollbar-width:none] sm:inline-flex [&::-webkit-scrollbar]:hidden"
      onKeyDown={(e) => {
        if (e.key !== "ArrowRight" && e.key !== "ArrowLeft") return;
        const i = tabs.findIndex((t) => t.id === value);
        const next = tabs[(i + (e.key === "ArrowRight" ? 1 : tabs.length - 1)) % tabs.length];
        onChange(next.id);
        e.currentTarget.querySelector<HTMLButtonElement>(`[data-tab="${next.id}"]`)?.focus();
      }}
    >
      {tabs.map((t) => {
        const active = t.id === value;
        return (
          <button
            key={t.id}
            type="button"
            role="tab"
            data-tab={t.id}
            aria-selected={active}
            tabIndex={active ? 0 : -1}
            onClick={() => onChange(t.id)}
            className={cn(
              "inline-flex h-9 shrink-0 items-center gap-2 rounded-lg px-4 text-sm font-medium transition-[background-color,color,box-shadow] duration-200",
              active ? "bg-paper text-ink shadow-soft" : "text-fg/75 hover:bg-paper/70 hover:text-fg",
            )}
          >
            {t.label}
            {t.count !== undefined && (
              <span
                className={cn(
                  "rounded-full px-1.5 text-xs tabular-nums",
                  active ? "bg-ink text-paper" : "bg-line text-ink-soft",
                )}
              >
                {t.count}
              </span>
            )}
          </button>
        );
      })}
    </div>
  );
}

export type HeroStat = { label: string; value: ReactNode; hint?: string; icon?: LucideIcon };

export type HeroFocus = {
  label: string;
  title: string;
  meta?: string;
  icon: LucideIcon;
  action?: { label: string; onClick: () => void };
};

/**
 * The header every dashboard opens with. Left: who you are and your status.
 * Right: the one thing worth doing next. Bottom: the key numbers in one strip.
 */
export function DashboardHero({
  initials,
  eyebrow,
  title,
  subtitle,
  actions,
  stats,
  focus,
  badge,
  children,
}: {
  initials: string;
  eyebrow: string;
  title: string;
  /** Shown beside the title, such as the verified check mark. */
  badge?: ReactNode;
  subtitle?: ReactNode;
  actions?: ReactNode;
  stats: HeroStat[];
  focus?: HeroFocus | null;
  /** Extra controls under the subtitle, such as a status switch. */
  children?: ReactNode;
}) {
  return (
    <section className="on-ink relative overflow-hidden rounded-[1.25rem] bg-[linear-gradient(135deg,var(--color-ink)_0%,var(--color-ink-2)_55%,var(--color-ink-3)_100%)] text-paper">
      {/* A faint dot texture, fading out towards the stats. */}
      <div
        aria-hidden
        className="pointer-events-none absolute inset-0 [background-image:radial-gradient(rgb(255_255_255/0.12)_1px,transparent_1.4px)] [background-size:20px_20px] [mask-image:linear-gradient(to_bottom_left,#000,transparent_60%)]"
      />
      <div className="relative grid gap-6 p-6 sm:p-8 lg:grid-cols-[minmax(0,1fr)_22rem] lg:items-center lg:gap-10">
        <div className="flex items-start gap-4 sm:gap-5">
          <span className="grid size-14 shrink-0 place-items-center rounded-full bg-paper font-display text-xl font-semibold tracking-[-0.03em] text-ink ring-4 ring-accent/80 sm:size-[4.5rem] sm:text-2xl">
            {initials}
          </span>
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="min-w-0">
                <p className="text-sm text-white/70">{eyebrow}</p>
                <h1 className="mt-0.5 flex items-center gap-2.5 font-display text-[clamp(1.9rem,3.6vw,2.6rem)] leading-[1.04] font-bold tracking-[-0.035em]">
                  {title}
                  {badge}
                </h1>
              </div>
              {actions && <div className="flex flex-wrap gap-2 lg:hidden">{actions}</div>}
            </div>
            {subtitle && <p className="mt-2 max-w-xl text-white/80">{subtitle}</p>}
            {children && <div className="mt-4">{children}</div>}
          </div>
        </div>

        <div className="flex flex-col gap-3">
          {actions && <div className="hidden justify-end gap-2 lg:flex">{actions}</div>}
          {focus && (
            <div className="rounded-[0.875rem] bg-paper p-4 text-fg shadow-pop sm:p-5">
              <p className="flex items-center gap-1.5 text-xs font-semibold tracking-[0.06em] text-ink uppercase">
                <focus.icon aria-hidden className="size-3.5" />
                {focus.label}
              </p>
              <p className="mt-1.5 font-display text-lg leading-snug font-bold tracking-[-0.02em]">{focus.title}</p>
              {focus.meta && <p className="mt-0.5 text-sm text-ink-soft">{focus.meta}</p>}
              {focus.action && (
                <button
                  type="button"
                  onClick={focus.action.onClick}
                  className="mt-3 inline-flex h-9 items-center gap-1.5 rounded-lg bg-ink px-3.5 text-sm font-medium text-paper transition-colors hover:bg-ink-3"
                >
                  {focus.action.label}
                  <ArrowRight aria-hidden className="size-4" />
                </button>
              )}
            </div>
          )}
        </div>
      </div>

      <dl
        className={cn(
          "relative grid border-t border-white/15 bg-black/10",
          stats.length === 3 && "grid-cols-3",
          stats.length === 4 && "grid-cols-2 sm:grid-cols-4",
          stats.length >= 5 && "grid-cols-2 sm:grid-cols-5",
        )}
      >
        {stats.map((st, i) => (
          <div
            key={st.label}
            className={cn(
              "min-w-0 px-5 py-4 sm:px-8 sm:py-5",
              i > 0 && "sm:border-l sm:border-white/15",
              stats.length >= 4 && i % 2 === 1 && "max-sm:border-l max-sm:border-white/15",
              stats.length >= 4 && i >= 2 && "max-sm:border-t max-sm:border-white/15",
              stats.length === 3 && i > 0 && "border-l border-white/15",
            )}
          >
            <dt className="flex items-center gap-1.5 text-xs text-white/70 sm:text-sm">
              {st.icon && <st.icon aria-hidden className="hidden size-4 shrink-0 sm:block" />}
              <span className="leading-tight sm:truncate">{st.label}</span>
            </dt>
            <dd className="mt-1 flex items-baseline gap-2">
              <span className="font-display text-2xl font-bold tracking-[-0.04em] tabular-nums sm:text-[2rem]">{st.value}</span>
              {st.hint && <span className="hidden truncate text-xs text-white/60 sm:inline">{st.hint}</span>}
            </dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

export function initialsOf(name: string) {
  return name
    .replace(/[^\p{L}\s]/gu, "")
    .split(/\s+/)
    .filter(Boolean)
    .map((p) => p[0])
    .slice(0, 2)
    .join("")
    .toUpperCase();
}
