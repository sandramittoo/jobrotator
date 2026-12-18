import { ArrowUpRight } from "lucide-react";
import type { Metadata } from "next";
import { LogoMark } from "@/components/layout/Logo";
import { Button } from "@/components/ui/Button";
import { Container } from "@/components/ui/SectionHeading";
import { PageTransition } from "@/components/ui/PageTransition";

export const metadata: Metadata = { title: "Page not found" };

export default function NotFound() {
  return (
    <PageTransition>
      <Container className="flex flex-col items-center py-28 text-center sm:py-36">
        <LogoMark spin className="size-20 text-fg" />
        <p className="mt-8 rounded-full border border-line-strong px-3 py-1 text-xs font-medium">
          404
        </p>
        <h1 className="mt-5 font-display text-[clamp(2.4rem,6vw,4rem)] leading-none font-bold tracking-[-0.035em]">
          This page rotated out.
        </h1>
        <p className="mt-5 max-w-md text-ink-soft">
          The page you are looking for does not exist or has moved. The job
          board is a good place to start again.
        </p>
        <div className="mt-8 flex flex-wrap justify-center gap-2.5">
          <Button href="/jobs">
            Browse jobs
            <ArrowUpRight aria-hidden className="size-4" />
          </Button>
          <Button href="/" variant="outline">
            Back to home
          </Button>
        </div>
      </Container>
    </PageTransition>
  );
}
