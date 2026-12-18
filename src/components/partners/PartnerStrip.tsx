import { ArrowUpRight } from "lucide-react";
import Link from "next/link";
import { PARTNERS } from "@/data/partners";
import { Container } from "@/components/ui/SectionHeading";
import { PartnerLogo } from "./PartnerLogo";

const CELL =
  "flex min-h-28 items-center justify-center border-r border-b border-dashed border-line-strong px-4 py-8 sm:min-h-32";

/**
 * Home page logo wall: one partner per cell of a dashed grid, with the last
 * cell inviting companies to join. The partners shown are samples.
 */
export function PartnerStrip() {
  return (
    <section aria-labelledby="partners-title" className="pt-16 sm:pt-20">
      <Container>
        <div className="flex flex-wrap items-end justify-between gap-x-6 gap-y-3">
          <h2
            id="partners-title"
            className="font-display text-xl font-bold tracking-[-0.02em] sm:text-2xl"
          >
            Supported by partners who believe in fair work
          </h2>
          <span className="rounded-full bg-surface px-2.5 py-0.5 text-sm text-mute">
            Sample partners
          </span>
        </div>
        <ul className="mt-6 grid grid-cols-2 border-t border-l border-dashed border-line-strong lg:grid-cols-4">
          {PARTNERS.map((p) => (
            <li key={p.id} className={CELL}>
              <PartnerLogo
                partner={p}
                size="md"
                mono
                className="max-sm:flex-col max-sm:gap-2.5 max-sm:text-center max-sm:text-[15px] max-sm:whitespace-normal"
              />
            </li>
          ))}
          <li className={`${CELL} col-span-2`}>
            <Link
              href="/sponsors"
              className="group flex flex-col items-center gap-1 text-center text-ink"
            >
              <span className="inline-flex items-center gap-1 font-display text-lg font-bold">
                Your company here
                <ArrowUpRight
                  aria-hidden
                  className="size-4 transition-transform duration-200 group-hover:-translate-y-0.5 group-hover:translate-x-0.5"
                />
              </span>
              <span className="text-sm text-mute">Become a partner</span>
            </Link>
          </li>
        </ul>
      </Container>
    </section>
  );
}
