import { ArrowUpRight, Check, Handshake, Info, Megaphone } from "lucide-react";
import type { Metadata } from "next";
import Link from "next/link";
import { FairScale } from "@/components/illustrations/Spots";
import { AdvertiseButton } from "@/components/payments/AdvertiseButton";
import { Button } from "@/components/ui/Button";
import { PageTransition } from "@/components/ui/PageTransition";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";
import { cn } from "@/lib/format";
import { MEMBERSHIP_FEATURES, MEMBERSHIPS } from "@/lib/platform/membership";
import { PLANS } from "@/lib/plans";

export const metadata: Metadata = {
  title: "Pricing",
  description:
    "Memberships for people looking for work, priced by stage of life, and options for employers. Paying more never moves anyone up the line.",
  alternates: { canonical: "/pricing" },
};

export default function PricingPage() {
  return (
    <PageTransition>
      <Container className="pt-10 pb-16 sm:pt-16">
        <div className="flex items-end justify-between gap-8">
          <div className="max-w-3xl">
            <Eyebrow>Pricing</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em]">
              Simple prices. A fair line for everyone.
            </h1>
            <p className="mt-5 text-lg leading-relaxed text-ink-soft">
              Memberships are priced by stage of life, not by perks. Every plan gets the same place in line, and paying
              more never moves anyone up.
            </p>
            <p className="mt-4 inline-flex items-center gap-1.5 rounded-md bg-surface px-2.5 py-1 text-sm text-mute">
              <Info aria-hidden className="size-3.5" />
              Sample prices in CAD, for demonstration
            </p>
          </div>
          <FairScale className="hidden w-60 shrink-0 xl:block" />
        </div>

        <section aria-labelledby="members-title" className="mt-14">
          <h2 id="members-title" className="font-display text-2xl font-bold tracking-[-0.03em] sm:text-3xl">
            For people looking for work
          </h2>
          <ul className="mt-6 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            {MEMBERSHIPS.map((m) => {
              const featured = m.id === "standard";
              return (
                <li
                  key={m.id}
                  className={cn(
                    "flex flex-col p-6",
                    featured ? "on-ink rounded-[1rem] bg-ink text-paper" : "card",
                  )}
                >
                  <div className="flex items-center justify-between gap-2">
                    <h3 className="font-display text-xl font-bold tracking-[-0.03em]">{m.name}</h3>
                    {featured && <span className="rounded-md bg-white/15 px-2 py-0.5 text-xs font-medium">Most members</span>}
                  </div>
                  <p className="mt-4 flex items-baseline gap-1">
                    <span className="font-display text-4xl font-bold tracking-[-0.04em] tabular-nums">
                      {m.price === 0 ? "Free" : `$${m.price}`}
                    </span>
                    {m.price > 0 && <span className={featured ? "text-white/75" : "text-mute"}>/ month</span>}
                  </p>
                  <p className={cn("mt-3 flex-1 text-sm", featured ? "text-white/80" : "text-ink-soft")}>{m.who}</p>
                  <Button href="/join" variant={featured ? "light" : "outline"} className="mt-6 w-full">
                    Join as {m.name.toLowerCase()}
                  </Button>
                </li>
              );
            })}
          </ul>
          <div className="card mt-3 p-6">
            <p className="font-medium text-fg">Every plan includes</p>
            <ul className="mt-3 grid gap-2 sm:grid-cols-2">
              {MEMBERSHIP_FEATURES.map((f) => (
                <li key={f} className="flex items-start gap-2.5 text-ink-soft">
                  <Check aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" strokeWidth={2.5} />
                  {f}
                </li>
              ))}
            </ul>
          </div>
        </section>

        <section aria-labelledby="employers-title" className="mt-16">
          <h2 id="employers-title" className="font-display text-2xl font-bold tracking-[-0.03em] sm:text-3xl">
            For corporations
          </h2>
          <div className="mt-6 grid gap-3 lg:grid-cols-3">
            <div className="card flex flex-col p-6">
              <h3 className="font-display text-xl font-bold tracking-[-0.03em]">Hire through the rotation</h3>
              <p className="mt-4 font-display text-4xl font-bold tracking-[-0.04em]">Free</p>
              <p className="mt-1 text-sm text-mute">to register and post openings</p>
              <ul className="mt-4 flex flex-1 flex-col gap-2 text-sm text-ink-soft">
                {["Post openings and same-day cover", "Offered to the best match, then the next", "Choose who joins your rotation groups"].map((f) => (
                  <li key={f} className="flex items-start gap-2.5">
                    <Check aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" strokeWidth={2.5} />
                    {f}
                  </li>
                ))}
              </ul>
              <Button href="/register" className="mt-6 w-full">
                Register your company
              </Button>
            </div>
            {PLANS.map((p) => (
              <div key={p.id} className="card flex flex-col p-6">
                <h3 className="flex items-center gap-2 font-display text-xl font-bold tracking-[-0.03em]">
                  <Megaphone aria-hidden className="size-5 text-ink" />
                  {p.name}
                </h3>
                <p className="mt-4 font-display text-4xl font-bold tracking-[-0.04em] tabular-nums">${p.price}</p>
                <p className="mt-1 text-sm text-mute">one time, per role</p>
                <ul className="mt-4 flex flex-1 flex-col gap-2 text-sm text-ink-soft">
                  {p.features.map((f) => (
                    <li key={f} className="flex items-start gap-2.5">
                      <Check aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" strokeWidth={2.5} />
                      {f}
                    </li>
                  ))}
                </ul>
                <AdvertiseButton planId={p.id} className="mt-6 w-full" />
              </div>
            ))}
          </div>

          <div className="mt-3 grid gap-3 lg:grid-cols-2">
            <div className="card flex items-start gap-4 p-6">
              <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-surface text-ink">
                <Handshake aria-hidden className="size-5" />
              </span>
              <div>
                <h3 className="font-display text-lg font-bold tracking-[-0.02em]">Hiring someone permanently</h3>
                <p className="mt-1 text-sm text-ink-soft">
                  Buy out a member&apos;s contract with Job Rotator. You set the amount, and every dollar is paid to them
                  as startup money for the new job.
                </p>
              </div>
            </div>
            <div className="card flex items-start gap-4 p-6">
              <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-surface text-ink">
                <Megaphone aria-hidden className="size-5" />
              </span>
              <div>
                <h3 className="font-display text-lg font-bold tracking-[-0.02em]">Sponsors and advertisers</h3>
                <p className="mt-1 text-sm text-ink-soft">Every partnership is shaped around your goals.</p>
                <Link href="/sponsors" className="mt-2 inline-flex items-center gap-1 text-sm font-medium text-ink underline-offset-4 hover:underline">
                  See sponsorship options
                  <ArrowUpRight aria-hidden className="size-3.5" />
                </Link>
              </div>
            </div>
          </div>
        </section>

        <p className="mt-12 text-ink-soft">
          Still have questions?{" "}
          <Link href="/faq" className="font-medium text-ink underline underline-offset-4">
            Read the FAQ
          </Link>{" "}
          or{" "}
          <Link href="/#contact" className="font-medium text-ink underline underline-offset-4">
            talk to us
          </Link>
          .
        </p>
      </Container>
    </PageTransition>
  );
}
