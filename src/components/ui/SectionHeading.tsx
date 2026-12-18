import type { ReactNode } from "react";
import { cn } from "@/lib/format";

/**
 * Small outlined pill label. An optional index (01, 02...) sits in a dark
 * inner pill, the same pattern as the "Now hiring" pill on the hero photo.
 */
export function Eyebrow({
  children,
  index,
  tone = "light",
}: {
  children: ReactNode;
  index?: string;
  tone?: "light" | "dark";
}) {
  return (
    <p
      className={cn(
        "inline-flex items-center gap-2 rounded-full border py-1 pr-3.5 text-xs font-medium",
        index ? "pl-1" : "pl-3.5",
        tone === "dark" ? "border-white/40 text-white" : "border-line-strong bg-paper text-fg",
      )}
    >
      {index && (
        <span
          className={cn(
            "rounded-full px-2 py-0.5 text-xs tabular-nums",
            tone === "dark" ? "bg-white text-fg" : "bg-ink text-paper",
          )}
        >
          {index}
        </span>
      )}
      {children}
    </p>
  );
}

export function SectionHeading({
  id,
  eyebrow,
  index,
  title,
  intro,
  className,
}: {
  id?: string;
  eyebrow?: string;
  /** Section number shown inside the eyebrow, such as "02". */
  index?: string;
  title: ReactNode;
  intro?: ReactNode;
  className?: string;
}) {
  return (
    <div className={cn("max-w-2xl", className)}>
      {eyebrow && (
        <div className="mb-5">
          <Eyebrow index={index}>{eyebrow}</Eyebrow>
        </div>
      )}
      <h2
        id={id}
        className="font-display text-[clamp(2.1rem,4.4vw,3.5rem)] leading-[1.02] font-bold tracking-[-0.04em] text-balance"
      >
        {title}
      </h2>
      {intro && <p className="mt-5 max-w-xl text-base leading-relaxed text-pretty text-ink-soft sm:text-lg">{intro}</p>}
    </div>
  );
}

export function Container({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cn("mx-auto w-full max-w-[1320px] px-5 sm:px-8", className)}>{children}</div>;
}
