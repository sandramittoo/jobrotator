"use client";

import {
  ArrowLeft,
  ArrowRight,
  ArrowUpRight,
  Check,
  Sparkles,
  Briefcase,
  Building2,
  Calculator,
  CalendarDays,
  Clock,
  HardHat,
  HeartHandshake,
  House,
  Map as MapIcon,
  Monitor,
  RotateCcw,
  Shuffle,
  Smile,
  Sun,
  TrendingUp,
  Users,
  Wallet,
  Wrench,
  Zap,
  type LucideIcon,
} from "lucide-react";
import Image from "next/image";
import Link from "next/link";
import { useEffect, useState } from "react";
import graduate from "@/assets/collage-graduate.jpg";
import builder from "@/assets/collage-builder.jpg";
import nurse from "@/assets/collage-nurse.jpg";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { Button } from "@/components/ui/Button";
import { CATEGORIES, JOB_TYPES, jobs, type Category, type Job, type JobType, type Location } from "@/data/jobs";
import { CATEGORY_BLURBS, QUIZ, TYPE_BLURBS, type QuizIcon, type QuizOption } from "@/data/quiz";
import { cn, formatSalary } from "@/lib/format";

const ICONS: Record<QuizIcon, LucideIcon> = {
  monitor: Monitor,
  users: Users,
  "hard-hat": HardHat,
  heart: HeartHandshake,
  calculator: Calculator,
  wrench: Wrench,
  smile: Smile,
  sun: Sun,
  shuffle: Shuffle,
  calendar: CalendarDays,
  briefcase: Briefcase,
  building: Building2,
  map: MapIcon,
  home: House,
  trending: TrendingUp,
  wallet: Wallet,
  zap: Zap,
  clock: Clock,
};

type Result = {
  category: Category;
  type: JobType;
  locations: Location[];
  /** Top fields with their share of the score, for the breakdown bars. */
  ranking: { category: Category; percent: number }[];
  matches: Job[];
};

/** Tally every answer's weights and rank the sample roles against the winners. */
function score(answers: QuizOption[]): Result {
  const cat = Object.fromEntries(CATEGORIES.map((c) => [c, 0])) as Record<Category, number>;
  const type = Object.fromEntries(JOB_TYPES.map((t) => [t, 0])) as Record<JobType, number>;
  const locations = new Set<Location>();
  for (const a of answers) {
    for (const [k, v] of Object.entries(a.weights.categories ?? {})) cat[k as Category] += v;
    for (const [k, v] of Object.entries(a.weights.types ?? {})) type[k as JobType] += v;
    a.weights.locations?.forEach((l) => locations.add(l));
  }
  const sorted = (Object.entries(cat) as [Category, number][]).sort((x, y) => y[1] - x[1]);
  const top = sorted.slice(0, 3).filter(([, v]) => v > 0);
  const total = top.reduce((n, [, v]) => n + v, 0) || 1;
  const jobType = (Object.entries(type) as [JobType, number][]).sort((x, y) => y[1] - x[1])[0][0];
  const matches = [...jobs]
    .map((j) => ({ j, s: cat[j.category] * 2 + type[j.type] + (locations.has(j.location) ? 2 : 0) }))
    .sort((a, b) => b.s - a.s)
    .slice(0, 3)
    .map((x) => x.j);
  return {
    category: sorted[0][0],
    type: jobType,
    locations: [...locations],
    ranking: top.map(([category, v]) => ({ category, percent: Math.round((v / total) * 100) })),
    matches,
  };
}

const KEYS = ["A", "B", "C", "D"];

export function WorkStyleQuiz() {
  const [started, setStarted] = useState(false);
  const [answers, setAnswers] = useState<QuizOption[]>([]);
  const [picked, setPicked] = useState<string | null>(null);
  const step = answers.length;
  const finished = step === QUIZ.length;

  function choose(option: QuizOption) {
    if (picked) return;
    setPicked(option.label);
    // A short beat so the picked state registers before the next question slides in.
    setTimeout(() => {
      setAnswers((a) => [...a, option]);
      setPicked(null);
    }, 320);
  }

  // Keyboard shortcuts: A to D or 1 to 4 pick an answer, Backspace goes back.
  useEffect(() => {
    if (!started || finished) return;
    function onKey(e: KeyboardEvent) {
      const target = e.target as HTMLElement | null;
      if (target?.closest("input, textarea, [contenteditable]") || e.metaKey || e.ctrlKey || e.altKey) return;
      const options = QUIZ[answers.length]?.options ?? [];
      const k = e.key.toUpperCase();
      const i = KEYS.indexOf(k) >= 0 ? KEYS.indexOf(k) : Number(k) - 1;
      if (i >= 0 && i < options.length) {
        e.preventDefault();
        choose(options[i]);
      } else if (e.key === "Backspace" && answers.length > 0) {
        e.preventDefault();
        setAnswers((a) => a.slice(0, -1));
      }
    }
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  });

  if (!started) return <QuizIntro onStart={() => setStarted(true)} />;
  if (finished)
    return (
      <QuizResult
        result={score(answers)}
        onRetake={() => {
          setAnswers([]);
        }}
      />
    );

  const q = QUIZ[step];
  return (
    <div className="mx-auto flex min-h-full w-full max-w-5xl flex-col px-5 py-6 sm:py-10">
      <div className="flex items-center gap-3">
        <button
          type="button"
          onClick={() => (step === 0 ? setStarted(false) : setAnswers((a) => a.slice(0, -1)))}
          aria-label={step === 0 ? "Back to the start" : "Previous question"}
          className="grid size-10 shrink-0 place-items-center rounded-full border border-line text-fg transition-colors hover:border-ink"
        >
          <ArrowLeft aria-hidden className="size-4" />
        </button>
        <ol
          aria-label={`Question ${step + 1} of ${QUIZ.length}`}
          className="grid flex-1 gap-1.5"
          style={{ gridTemplateColumns: `repeat(${QUIZ.length}, minmax(0, 1fr))` }}
        >
          {QUIZ.map((x, i) => (
            <li key={x.id} className="h-1.5 overflow-hidden rounded-full bg-surface">
              <span
                className={cn(
                  "block h-full rounded-full bg-ink transition-[width] duration-500 ease-[cubic-bezier(0.22,1,0.36,1)]",
                  i < step ? "w-full" : i === step ? "w-1/3" : "w-0",
                )}
              />
            </li>
          ))}
        </ol>
        <span className="w-12 text-right text-sm text-ink-soft tabular-nums">
          {step + 1}/{QUIZ.length}
        </span>
      </div>

      <fieldset key={q.id} className="mt-10 grid flex-1 content-start gap-8 sm:mt-14 lg:grid-cols-[minmax(0,0.85fr)_minmax(0,1.15fr)] lg:gap-14">
        <div className="animate-rise">
          <p className="font-display text-sm font-bold text-ink tabular-nums">
            Question {String(step + 1).padStart(2, "0")}
          </p>
          <legend className="mt-3 font-display text-[clamp(1.9rem,4vw,3rem)] leading-[1.04] font-bold tracking-[-0.035em] text-balance">
            {q.question}
          </legend>
          <p className="mt-4 text-ink-soft">Pick the one that sounds most like you. There are no wrong answers.</p>
          <p className="mt-6 hidden text-sm text-mute lg:block">
            Tip: press{" "}
            {q.options.map((_, i) => (
              <kbd key={i} className="mx-0.5 rounded-md border border-line-strong bg-paper px-1.5 py-0.5 font-sans text-xs font-medium text-fg">
                {KEYS[i]}
              </kbd>
            ))}{" "}
            to answer.
          </p>
        </div>
        <div className="grid gap-3">
          {q.options.map((o, i) => {
            const Icon = ICONS[o.icon];
            const isPicked = picked === o.label;
            return (
              <button
                key={o.label}
                type="button"
                onClick={() => choose(o)}
                aria-pressed={isPicked}
                aria-keyshortcuts={KEYS[i]}
                style={{ animationDelay: `${60 + i * 60}ms` }}
                className={cn(
                  "group relative flex animate-rise items-center gap-4 overflow-hidden rounded-[0.875rem] border p-4 text-left transition-[border-color,background-color,transform,box-shadow] duration-200 active:scale-[0.99] sm:p-5",
                  isPicked
                    ? "border-ink bg-ink text-paper shadow-lift"
                    : "border-line bg-paper hover:-translate-y-0.5 hover:border-ink hover:shadow-lift",
                )}
              >
                <span
                  className={cn(
                    "grid size-12 shrink-0 place-items-center rounded-xl transition-colors",
                    isPicked ? "bg-white/15 text-paper" : "bg-surface text-ink group-hover:bg-tint",
                  )}
                >
                  <Icon aria-hidden className="size-5" />
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block text-[17px] font-medium">{o.label}</span>
                  <span className={cn("block text-sm", isPicked ? "text-white/80" : "text-ink-soft")}>{o.hint}</span>
                </span>
                <span
                  aria-hidden
                  className={cn(
                    "grid size-8 shrink-0 place-items-center rounded-lg border text-xs font-semibold transition-colors",
                    isPicked ? "border-white/30 bg-white text-ink" : "border-line text-ink-soft group-hover:border-ink group-hover:text-ink",
                  )}
                >
                  {isPicked ? <Check className="size-4" strokeWidth={3} /> : KEYS[i]}
                </span>
              </button>
            );
          })}
        </div>
      </fieldset>
    </div>
  );
}

function QuizIntro({ onStart }: { onStart: () => void }) {
  return (
    <div className="mx-auto grid min-h-full w-full max-w-5xl content-center items-center gap-10 px-5 py-10 lg:grid-cols-[minmax(0,1.1fr)_minmax(0,0.9fr)]">
      <div className="animate-rise">
        <p className="inline-flex items-center gap-2 rounded-full bg-accent-soft px-3 py-1 text-sm font-medium text-accent-deep">
          <Sparkles aria-hidden className="size-4" />
          Work style quiz
        </p>
        <h3 className="mt-5 font-display text-[clamp(2.2rem,5vw,3.6rem)] leading-[1] font-bold tracking-[-0.035em] text-balance">
          Find the kind of work that fits you.
        </h3>
        <p className="mt-5 max-w-md text-lg leading-relaxed text-ink-soft">
          Six quick questions about how you like to work. We will suggest the fields, hours and roles that suit
          you best.
        </p>
        <ul className="mt-6 flex flex-wrap gap-2 text-sm text-ink-soft">
          {["6 questions", "About 2 minutes", "No sign up needed"].map((t) => (
            <li key={t} className="rounded-full border border-line px-3 py-1">
              {t}
            </li>
          ))}
        </ul>
        <Button size="lg" className="mt-8" onClick={onStart} autoFocus>
          Start the quiz
          <ArrowRight aria-hidden className="size-4" />
        </Button>
      </div>
      <div aria-hidden className="relative hidden h-[22rem] animate-rise [animation-delay:100ms] lg:block">
        {[
          { src: graduate, cls: "left-0 top-6 w-[44%] -rotate-3" },
          { src: nurse, cls: "left-[30%] top-0 w-[42%] z-10 rotate-2" },
          { src: builder, cls: "right-0 top-12 w-[40%] rotate-3" },
        ].map((t, i) => (
          <div key={i} className={cn("absolute overflow-hidden rounded-[1rem] border-4 border-paper shadow-lift", t.cls)}>
            <Image src={t.src} alt="" placeholder="blur" sizes="220px" className="aspect-[3/4] w-full object-cover" />
          </div>
        ))}
        <div className="absolute right-6 bottom-0 left-6 z-20 flex items-center gap-3 rounded-xl bg-paper p-3.5 shadow-lift">
          <span className="grid size-10 place-items-center rounded-xl bg-ink text-paper">
            <Sparkles className="size-5" />
          </span>
          <span className="text-sm">
            <span className="block font-medium text-fg">Your match: Healthcare</span>
            <span className="block text-mute">Steady, caring, great with people</span>
          </span>
        </div>
      </div>
    </div>
  );
}

/** Links leave the tool by changing the URL, which closes the sheet on its own. */
function QuizResult({ result, onRetake }: { result: Result; onRetake: () => void }) {
  return (
    <div className="mx-auto w-full max-w-5xl px-5 py-8 sm:py-12" role="status" aria-live="polite">
      <div className="grid gap-4 lg:grid-cols-[minmax(0,1.25fr)_minmax(0,0.75fr)]">
        <div className="on-ink relative animate-rise overflow-hidden rounded-[1.125rem] bg-ink p-7 text-paper sm:p-10">
          <div aria-hidden className="pointer-events-none absolute -top-20 -right-16 size-72 rounded-full border-[24px] border-white/[0.06]" />
          <span className="relative grid size-14 place-items-center rounded-xl bg-white/15 text-paper">
            <CategoryIcon category={result.category} className="size-6" />
          </span>
          <p className="relative mt-6 text-white/75">Your work style</p>
          <h3 className="relative mt-1 font-display text-[clamp(1.9rem,4.2vw,2.9rem)] leading-[1.04] font-bold tracking-[-0.04em] text-balance">
            You would thrive in <span className="text-accent">{result.category}</span>, with {TYPE_BLURBS[result.type]}.
          </h3>
          <p className="relative mt-4 max-w-lg leading-relaxed text-white/80">{CATEGORY_BLURBS[result.category]}</p>
          <div className="relative mt-7 flex flex-wrap gap-2.5">
            <Button href="/join" variant="light">
              Create your profile
              <ArrowUpRight aria-hidden className="size-4" />
            </Button>
            <Button href={`/jobs?category=${encodeURIComponent(result.category)}`} variant="outline-light">
              See {result.category} roles
            </Button>
          </div>
        </div>

        <div className="animate-rise rounded-[1.125rem] border border-line bg-paper p-6 [animation-delay:90ms] sm:p-7">
          <h4 className="font-display text-lg font-bold tracking-[-0.02em]">Your best fits</h4>
          <p className="text-sm text-mute">Use these as your primary, second and third skill.</p>
          <ol className="mt-5 flex flex-col gap-4">
            {result.ranking.map((r, i) => (
              <li key={r.category}>
                <div className="flex items-center justify-between gap-3">
                  <span className="flex items-center gap-2.5 font-medium text-fg">
                    <span className={cn("grid size-8 place-items-center rounded-lg", i === 0 ? "bg-ink text-paper" : "bg-surface text-ink")}>
                      <CategoryIcon category={r.category} className="size-4" />
                    </span>
                    {r.category}
                  </span>
                  <span className="text-sm font-medium text-ink tabular-nums">{r.percent}%</span>
                </div>
                <div className="mt-2 h-2 overflow-hidden rounded-full bg-surface">
                  <div
                    className="h-full origin-left animate-[bar-grow_0.9s_cubic-bezier(0.22,1,0.36,1)_both] rounded-full bg-ink"
                    style={{ width: `${r.percent}%`, animationDelay: `${250 + i * 120}ms` }}
                  />
                </div>
              </li>
            ))}
          </ol>
          <button
            type="button"
            onClick={onRetake}
            className="mt-6 inline-flex items-center gap-1.5 text-sm font-medium text-ink underline-offset-4 hover:underline"
          >
            <RotateCcw aria-hidden className="size-4" />
            Retake the quiz
          </button>
        </div>
      </div>

      <h4 className="mt-10 font-display text-xl font-bold tracking-[-0.03em]">Roles that match you</h4>
      <ul className="mt-4 grid gap-3 sm:grid-cols-3">
        {result.matches.map((job, i) => (
          <li key={job.id} className="animate-rise" style={{ animationDelay: `${200 + i * 90}ms` }}>
            <Link
              href={`/jobs?id=${job.id}`}
              className="group flex h-full flex-col rounded-[0.875rem] border border-line bg-paper p-5 transition-[border-color,transform,box-shadow] duration-200 hover:-translate-y-0.5 hover:border-ink hover:shadow-lift"
            >
              <span className="flex items-center justify-between">
                <span className="grid size-10 place-items-center rounded-xl bg-surface text-ink">
                  <CategoryIcon category={job.category} className="size-4" />
                </span>
                <ArrowUpRight aria-hidden className="size-4 text-mute transition-transform group-hover:translate-x-0.5 group-hover:-translate-y-0.5 group-hover:text-ink" />
              </span>
              <span className="mt-5 font-medium leading-snug text-fg">{job.title}</span>
              <span className="mt-1 text-sm text-ink-soft">
                {job.company} · {job.location}
              </span>
              {job.salary && <span className="mt-auto pt-4 text-sm font-medium text-ink">{formatSalary(job.salary)}</span>}
            </Link>
          </li>
        ))}
      </ul>
      <p className="mt-6 text-sm text-mute">A light-hearted guide based on your answers, matched against our sample listings.</p>
    </div>
  );
}
