import { Info } from "lucide-react";
import type { Metadata } from "next";
import { Suspense } from "react";
import { JobBoard } from "@/components/jobs/JobBoard";
import { AdvertiseButton } from "@/components/payments/AdvertiseButton";
import { CareerTools } from "@/components/tools/CareerTools";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";
import { PageTransition } from "@/components/ui/PageTransition";

export const metadata: Metadata = {
  title: "Jobs",
  description:
    "Search open roles in tech, finance, culinary, hospitality, healthcare, administrative, construction and customer service.",
  alternates: { canonical: "/jobs" },
  openGraph: {
    title: "Jobs | Job Rotator",
    description: "Search open roles and apply in minutes.",
    url: "/jobs",
  },
};

function BoardSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-3">
      <div className="h-14 skeleton rounded-xl" />
      <div className="h-12 skeleton rounded-xl" />
      <div className="mt-8 grid gap-6 lg:grid-cols-[1fr_1.25fr]">
        <div className="flex flex-col gap-3">
          {[0, 1, 2, 3].map((i) => (
            <div
              key={i}
              className="h-32 skeleton rounded-[1rem]"
            />
          ))}
        </div>
        <div className="hidden h-[32rem] skeleton rounded-[1rem] lg:block" />
      </div>
    </div>
  );
}

export default function JobsPage() {
  return (
    <PageTransition>
      <Container className="relative pt-8 pb-16 sm:pt-16">
        <div
          aria-hidden
          className="dot-field inset-x-0 top-0 -z-10 h-80 [mask-image:radial-gradient(ellipse_60%_80%_at_70%_0%,#000_10%,transparent_75%)]"
        />
        <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_24rem] lg:items-end lg:gap-12">
          <div>
            <Eyebrow>Job board</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em]">
              Everybody gets a turn.
            </h1>
            <p className="mt-4 max-w-xl text-lg leading-relaxed text-ink-soft">
              Search roles, save the ones you like and apply in a few minutes.
            </p>
            <p className="mt-4 flex flex-wrap items-center gap-x-4 gap-y-2 text-sm text-mute">
              <span className="inline-flex items-center gap-1.5 rounded-full bg-surface px-3 py-1">
                <Info aria-hidden className="size-3.5" />
                Sample listings for demonstration
              </span>
              <span className="hidden items-center gap-1 sm:inline-flex">
                Hiring?
                <AdvertiseButton variant="link" label="Advertise a role" />
              </span>
            </p>
          </div>
          <Suspense fallback={null}>
            <CareerTools />
          </Suspense>
        </div>

        <div className="mt-8 sm:mt-10">
          <Suspense fallback={<BoardSkeleton />}>
            <JobBoard />
          </Suspense>
        </div>
      </Container>
    </PageTransition>
  );
}
