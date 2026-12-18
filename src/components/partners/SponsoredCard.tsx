import { ArrowUpRight, Sparkles } from "lucide-react";
import Link from "next/link";
import { SPONSORED_PARTNER, type Partner } from "@/data/partners";
import { PartnerMarkTile } from "./PartnerLogo";

/**
 * A sponsored placement for the job board, styled as a member perk coupon:
 * the offer up top, a tear line, then who it is from. Clearly labelled and
 * never ranked as a job.
 */
export function SponsoredCard({
  partner = SPONSORED_PARTNER,
}: {
  partner?: Partner;
}) {
  return (
    <aside
      aria-label={`Sponsored by ${partner.name}`}
      className="relative overflow-hidden rounded-[1rem] border border-line bg-paper"
    >
      {/* The offer, on a soft wash of the sponsor's colour. */}
      <div
        className="px-5 pt-5 pb-6"
        style={{
          background: `linear-gradient(160deg, color-mix(in srgb, ${partner.color} 12%, white), color-mix(in srgb, ${partner.color} 3%, white) 70%)`,
        }}
      >
        <div className="flex items-center justify-between gap-3">
          <span
            className="inline-flex items-center gap-1.5 text-xs font-semibold tracking-[0.08em] uppercase"
            style={{ color: partner.color }}
          >
            <Sparkles aria-hidden className="size-3.5" />
            Member perk
          </span>
          <span className="rounded-full border border-line bg-paper/80 px-2.5 py-0.5 text-xs text-mute">
            Sponsored · Sample
          </span>
        </div>
        <div className="mt-4 flex gap-4">
          <PartnerMarkTile partner={partner} className="size-12" />
          <div className="min-w-0">
            <p className="font-display text-xl leading-tight font-bold tracking-[-0.02em] text-fg">
              {partner.offer}
            </p>
            <p className="mt-1.5 text-sm leading-relaxed text-ink-soft">
              {partner.tagline}
            </p>
          </div>
        </div>
      </div>

      {/* Tear line with a notch on each side, like a ticket. */}
      <div
        aria-hidden
        className="relative h-0 border-t-2 border-dashed border-line-strong"
      >
        <span className="absolute -top-2.5 -left-2.5 size-5 rounded-full border border-line bg-paper" />
        <span className="absolute -top-2.5 -right-2.5 size-5 rounded-full border border-line bg-paper" />
      </div>

      <div className="flex items-center justify-between gap-3 px-5 py-3.5">
        <span
          className="truncate text-sm font-semibold"
          style={{ color: partner.color }}
        >
          {partner.name}
        </span>
        <Link
          href="/sponsors"
          className="inline-flex h-9 shrink-0 items-center gap-1 rounded-full px-4 text-sm font-medium text-white transition-[filter] hover:brightness-110"
          style={{ background: partner.color }}
        >
          See the offer
          <ArrowUpRight aria-hidden className="size-3.5" />
        </Link>
      </div>
    </aside>
  );
}
