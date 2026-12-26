"use client";

import {
  ArrowUpRight,
  Building2,
  CalendarCheck,
  ClipboardList,
  FileSearch,
  Handshake,
  RefreshCw,
  UserRound,
  UserRoundSearch,
  type LucideIcon,
} from "lucide-react";
import Image, { type StaticImageData } from "next/image";
import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import colleagues from "@/assets/colleagues.jpg";
import workers from "@/assets/workers.jpg";
import { Button } from "@/components/ui/Button";
import { Container, SectionHeading } from "@/components/ui/SectionHeading";
import { cn } from "@/lib/format";

type Step = { icon: LucideIcon; title: string; body: string };

type Tab = {
  id: string;
  label: string;
  caption: string;
  photo: StaticImageData;
  alt: string;
  position: string;
  steps: Step[];
  cta: { href: string; label: string };
};

const TAB_ICONS: Record<string, LucideIcon> = {
  candidates: UserRound,
  employers: Building2,
};

const TABS: Tab[] = [
  {
    id: "candidates",
    label: "For Candidates",
    caption: "Work that fits your skills, your hours and your life.",
    photo: workers,
    alt: "Two smiling workers in blue hi-vis coveralls standing on a work site",
    position: "object-[50%_35%]",
    cta: { href: "/join", label: "Create your profile" },
    steps: [
      {
        icon: UserRoundSearch,
        title: "Create your profile",
        body: "Add up to three skills, the kind of work you want and when you can start. More skills means more doors.",
      },
      {
        icon: CalendarCheck,
        title: "See your place in line",
        body: "Every opening that fits puts you in line. You can see exactly where you stand, with no favourites.",
      },
      {
        icon: RefreshCw,
        title: "Say yes, then keep moving",
        body: "When it is your turn, accept or pass to the next person. Each placement adds experience and a reference.",
      },
    ],
  },
  {
    id: "employers",
    label: "For Corporations",
    caption: "People who are ready to make an impact from day one.",
    photo: colleagues,
    alt: "Three colleagues reviewing a tablet together outside an office building",
    position: "object-[45%_35%]",
    cta: { href: "/hire", label: "Post an opening" },
    steps: [
      {
        icon: ClipboardList,
        title: "Post an opening or ask for cover",
        body: "A new role, a seasonal crew or cover while someone is sick, on leave or taking a break.",
      },
      {
        icon: FileSearch,
        title: "The rotation offers it",
        body: "The best-matched person in line gets the offer first. If they pass, it moves to the next, automatically.",
      },
      {
        icon: Handshake,
        title: "Plug in, plug out",
        body: "Cover starts on time and leaves when your person returns. Want to keep someone? Buy out their contract and the buyout is paid to them as startup money.",
      },
    ],
  },
];

export function HowItWorks() {
  const [active, setActive] = useState(0);
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);
  // The highlight takes the active tab's real position and width, measured
  // after fonts load and again whenever the tabs resize.
  const [pill, setPill] = useState<{ left: number; width: number } | null>(
    null,
  );

  useEffect(() => {
    const measure = () => {
      const tab = tabRefs.current[active];
      if (tab) setPill({ left: tab.offsetLeft, width: tab.offsetWidth });
    };
    measure();
    let cancelled = false;
    document.fonts?.ready.then(() => !cancelled && measure());
    const ro = new ResizeObserver(measure);
    tabRefs.current.forEach((t) => t && ro.observe(t));
    return () => {
      cancelled = true;
      ro.disconnect();
    };
  }, [active]);

  function onKeyDown(e: KeyboardEvent<HTMLDivElement>) {
    const last = TABS.length - 1;
    const next =
      e.key === "ArrowRight"
        ? active === last
          ? 0
          : active + 1
        : e.key === "ArrowLeft"
          ? active === 0
            ? last
            : active - 1
          : e.key === "Home"
            ? 0
            : e.key === "End"
              ? last
              : null;
    if (next === null) return;
    e.preventDefault();
    setActive(next);
    tabRefs.current[next]?.focus();
  }

  const tab = TABS[active];

  return (
    <section aria-labelledby="how-title" className="py-24 sm:py-32">
      <Container>
        <div className="flex flex-col gap-8 lg:flex-row lg:items-end lg:justify-between">
          <SectionHeading
            id="how-title"
            eyebrow="How it works"
            index="01"
            title="A smooth process from first hello to first day."
          />
          <div
            role="tablist"
            aria-label="Choose a path"
            onKeyDown={onKeyDown}
            className="relative flex rounded-full border border-line bg-surface p-1.5 sm:inline-flex sm:self-start lg:self-auto"
          >
            {/* The highlight slides to the active tab's measured position and width. */}
            <span
              aria-hidden
              className={cn(
                "absolute inset-y-1.5 left-0 rounded-full bg-paper shadow-lift ring-1 ring-line",
                // No slide on the first measurement, only between tabs.
                pill &&
                  "transition-[translate,width] duration-500 ease-[cubic-bezier(0.22,1,0.36,1)]",
              )}
              style={
                pill
                  ? { translate: `${pill.left}px 0`, width: pill.width }
                  : { display: "none" }
              }
            />
            {TABS.map((t, i) => (
              <button
                key={t.id}
                ref={(el) => {
                  tabRefs.current[i] = el;
                }}
                id={`tab-${t.id}`}
                type="button"
                role="tab"
                aria-selected={i === active}
                aria-controls={`panel-${t.id}`}
                tabIndex={i === active ? 0 : -1}
                onClick={() => setActive(i)}
                className={cn(
                  "relative inline-flex h-11 flex-1 items-center justify-center gap-2 rounded-full px-2 text-[0.8125rem] font-semibold whitespace-nowrap transition-colors duration-300 min-[380px]:text-sm sm:flex-none sm:px-7",
                  i === active ? "text-ink" : "text-ink-soft hover:text-fg",
                  // Until the highlight is measured, the active tab carries its own background.
                  i === active && !pill && "bg-paper shadow-lift",
                )}
              >
                {(() => {
                  const Icon = TAB_ICONS[t.id];
                  return Icon ? <Icon aria-hidden className="size-4 shrink-0 max-[379px]:hidden" /> : null;
                })()}
                {t.label}
              </button>
            ))}
          </div>
        </div>

        <div className="mt-12 grid grid-cols-1 gap-3 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
          {/* Photo for each path; they crossfade when the tab changes. */}
          <div className="relative isolate min-h-[320px] overflow-hidden rounded-[1rem] bg-taupe sm:min-h-[420px]">
            {TABS.map((t, i) => (
              <Image
                key={t.id}
                src={t.photo}
                alt={t.alt}
                aria-hidden={i !== active}
                fill
                placeholder="blur"
                sizes="(min-width: 1024px) 600px, 100vw"
                className={cn(
                  "-z-10 object-cover transition-[opacity,scale] duration-700 ease-[cubic-bezier(0.22,1,0.36,1)]",
                  t.position,
                  i === active
                    ? "scale-100 opacity-100"
                    : "scale-[1.04] opacity-0",
                )}
              />
            ))}
            <div
              aria-hidden
              className="absolute inset-0 -z-10 bg-[linear-gradient(0deg,rgb(20_18_16/0.6)_0%,transparent_45%)]"
            />
            <div className="absolute inset-x-0 bottom-0 flex items-end justify-between gap-4 p-5 text-white sm:p-6">
              <p
                key={tab.id}
                className="max-w-xs animate-rise font-display text-xl leading-tight font-bold tracking-[-0.03em] text-balance sm:text-2xl"
              >
                {tab.caption}
              </p>
              <span className="rounded-full border border-white/50 px-3 py-1 text-xs font-medium whitespace-nowrap">
                {tab.label}
              </span>
            </div>
          </div>

          <div
            key={tab.id}
            id={`panel-${tab.id}`}
            role="tabpanel"
            aria-labelledby={`tab-${tab.id}`}
            tabIndex={0}
            className="rounded-[1rem]"
          >
            <ol className="flex h-full flex-col gap-3">
              {tab.steps.map((step, i) => (
                <li
                  key={step.title}
                  data-spotlight
                  style={{ animationDelay: `${i * 80}ms` }}
                  className="card flex flex-1 animate-rise gap-5 p-5 sm:p-6"
                >
                  <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-surface text-ink">
                    <step.icon aria-hidden className="size-5" />
                  </span>
                  <div className="min-w-0">
                    <span className="font-display text-sm font-bold text-accent-deep">
                      Step {String(i + 1).padStart(2, "0")}
                    </span>
                    <h3 className="mt-1 font-display text-xl font-bold tracking-[-0.03em] sm:text-2xl">
                      {step.title}
                    </h3>
                    <p className="mt-2 leading-relaxed text-ink-soft">
                      {step.body}
                    </p>
                  </div>
                </li>
              ))}
            </ol>
            <Button
              href={tab.cta.href}
              size="lg"
              className="mt-4 w-full sm:w-auto"
            >
              {tab.cta.label}
              <ArrowUpRight aria-hidden className="size-4" />
            </Button>
          </div>
        </div>
      </Container>
    </section>
  );
}
