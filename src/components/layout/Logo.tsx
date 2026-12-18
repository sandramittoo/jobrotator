import Link from "next/link";
import { cn } from "@/lib/format";

/**
 * The rotation mark: a briefcase inside two arrows chasing each other round,
 * "jobs on rotation". Simple enough to read small and to embroider.
 */
export function LogoMark({
  className,
  spin = false,
}: {
  className?: string;
  spin?: boolean;
}) {
  return (
    <svg
      viewBox="0 0 32 32"
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden
      className={className}
    >
      <g
        strokeWidth="2.4"
        className={cn(
          "origin-center transition-transform duration-700 ease-out group-hover:rotate-180",
          spin && "animate-spin-slow",
        )}
      >
        <path d="M3.25 12.58A13.2 13.2 0 0 1 27.96 10.42M25.18 8.47L27.96 10.42L28.26 7.03" />
        <path d="M28.75 19.42A13.2 13.2 0 0 1 4.04 21.58M6.82 23.53L4.04 21.58L3.74 24.97" />
      </g>
      <g strokeWidth="2.2">
        <rect x="9.5" y="13" width="13" height="9.5" rx="1.8" />
        <path d="M13.4 13v-1.6a1.3 1.3 0 0 1 1.3-1.3h2.6a1.3 1.3 0 0 1 1.3 1.3V13" />
        <path d="M9.5 17h13" />
      </g>
    </svg>
  );
}

export function Logo({
  tone = "ink",
  className,
  intro = false,
  collapsed = false,
}: {
  tone?: "ink" | "paper";
  className?: string;
  /** Turn the mark once when the page loads. */
  intro?: boolean;
  /** Fold the wordmark away and show only the mark, as the header does once the page scrolls. */
  collapsed?: boolean;
}) {
  return (
    <Link
      href="/"
      aria-label="Job Rotator home"
      className={cn(
        "group inline-flex items-center rounded-lg transition-colors duration-300",
        tone === "ink" ? "text-ink" : "text-paper",
        className,
      )}
    >
      <span className={cn("inline-flex", intro && "animate-spin-once")}>
        <LogoMark className="size-9 sm:size-10" />
      </span>
      <span
        aria-hidden={collapsed}
        className={cn(
          "overflow-hidden font-display text-[1.3rem] leading-none font-semibold tracking-[-0.025em] whitespace-nowrap transition-[max-width,opacity,margin] duration-300 ease-out sm:text-[1.45rem]",
          collapsed
            ? "ml-0 max-w-0 opacity-0"
            : "ml-2.5 max-w-[14rem] opacity-100",
        )}
      >
        Job Rotator
      </span>
    </Link>
  );
}
