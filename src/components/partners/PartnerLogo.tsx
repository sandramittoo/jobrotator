import {
  Coffee,
  Hammer,
  Landmark,
  Orbit,
  Package,
  Wheat,
  type LucideIcon,
} from "lucide-react";
import type { Partner, PartnerMark } from "@/data/partners";
import { cn } from "@/lib/format";

const MARKS: Record<PartnerMark, LucideIcon> = {
  wheat: Wheat,
  coffee: Coffee,
  hammer: Hammer,
  package: Package,
  landmark: Landmark,
  orbit: Orbit,
};

const STYLES: Record<Partner["style"], string> = {
  display: "font-display font-semibold tracking-[-0.03em]",
  serif: "font-serif italic font-medium tracking-[-0.01em]",
  caps: "font-sans font-bold uppercase tracking-[0.14em] text-[0.78em]",
  lower: "font-display font-bold lowercase tracking-[-0.04em]",
};

/** A sample partner's logo: a coloured mark and a wordmark in the brand's own style. */
export function PartnerLogo({
  partner,
  size = "md",
  mono = false,
  className,
}: {
  partner: Partner;
  size?: "sm" | "md" | "lg";
  /** Greyscale, for logo walls; colour returns on hover. */
  mono?: boolean;
  className?: string;
}) {
  const Mark = MARKS[partner.mark];
  return (
    <span
      className={cn(
        "inline-flex items-center gap-2 whitespace-nowrap",
        size === "sm" && "text-sm",
        size === "md" && "text-[18px]",
        size === "lg" && "text-[22px]",
        mono &&
          "opacity-60 grayscale transition-[filter,opacity] duration-300 hover:opacity-100 hover:grayscale-0",
        className,
      )}
      style={{ color: partner.color }}
    >
      <span
        className={cn(
          "grid shrink-0 place-items-center rounded-lg text-white",
          size === "sm" ? "size-6" : size === "md" ? "size-7" : "size-9",
        )}
        style={{ background: partner.color }}
      >
        <Mark
          aria-hidden
          className={size === "lg" ? "size-5" : "size-4"}
          strokeWidth={2.25}
        />
      </span>
      <span className={STYLES[partner.style]}>{partner.name}</span>
    </span>
  );
}

/** A partner's mark on its brand colour, for cards that show the mark alone. */
export function PartnerMarkTile({
  partner,
  className,
}: {
  partner: Partner;
  className?: string;
}) {
  const Mark = MARKS[partner.mark];
  return (
    <span
      aria-hidden
      className={cn(
        "grid shrink-0 place-items-center rounded-xl text-white",
        className,
      )}
      style={{ background: partner.color }}
    >
      <Mark className="size-6" strokeWidth={2.25} />
    </span>
  );
}
