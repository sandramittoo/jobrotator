import { ArrowUpRight, MapPin, Search } from "lucide-react";
import Form from "next/form";
import Link from "next/link";
import { Button } from "@/components/ui/Button";
import { Select } from "@/components/ui/fields";
import { Container } from "@/components/ui/SectionHeading";
import { LOCATIONS } from "@/data/jobs";
import { HeroBubbles } from "./HeroBubbles";
import { HeroField } from "./HeroField";
import { HeroStage } from "./HeroStage";

export function Hero() {
  return (
    <section aria-labelledby="hero-title" className="relative pt-12 sm:pt-16">
      <HeroField />
      <HeroBubbles />
      <Container className="relative flex flex-col items-center text-center">
        <p className="mb-7 inline-flex animate-rise items-center gap-2 rounded-full border border-line bg-paper px-3.5 py-1.5 text-xs font-medium text-ink-soft">
          Recruitment <span aria-hidden className="text-line-strong">/</span> Placement{" "}
          <span aria-hidden className="text-line-strong">/</span> Workforce rotation
        </p>
        <h1
          id="hero-title"
          className="max-w-4xl animate-rise font-display text-[clamp(2.6rem,6.6vw,5rem)] leading-[1.02] font-bold tracking-[-0.035em] text-balance"
        >
          Connecting Talent with <span className="font-serif font-normal tracking-[-0.02em] whitespace-nowrap text-ink">Opportunity.</span>
        </h1>
        <p className="mt-6 max-w-md animate-rise text-base leading-relaxed text-pretty text-ink-soft [animation-delay:80ms] sm:text-lg">
          Find work that fits your life, or find the people who will move your business forward.
        </p>
        <div className="mt-8 flex animate-rise flex-wrap justify-center gap-2.5 [animation-delay:160ms]">
          <Button href="/join">
            I&apos;m looking for work
            <ArrowUpRight aria-hidden className="size-4" />
          </Button>
          <Button href="/register" variant="outline">
            I&apos;m hiring
            <ArrowUpRight aria-hidden className="size-4" />
          </Button>
        </div>
        <HeroSearch />
        <p className="mt-4 animate-rise text-sm text-ink-soft [animation-delay:320ms]">
          Not sure where to start?{" "}
          <Link
            href="/jobs?tool=quiz"
            className="inline-flex items-center gap-1 font-medium text-fg underline decoration-line-strong decoration-1 underline-offset-4 transition-colors hover:decoration-ink"
          >
            Take the 2-minute work style quiz
            <ArrowUpRight aria-hidden className="size-3.5" />
          </Link>
        </p>
      </Container>

      <Container className="mt-10 sm:mt-12">
        <HeroStage />
      </Container>
    </section>
  );
}

function HeroSearch() {
  return (
    <Form
      action="/jobs"
      role="search"
      aria-label="Search jobs"
      className="mt-8 grid w-full max-w-2xl animate-rise gap-1 rounded-[1.125rem] border border-line bg-paper p-1.5 text-left [animation-delay:240ms] sm:grid-cols-[1.3fr_1fr_auto]"
    >
      <label className="flex items-center gap-3 rounded-xl px-4 py-2 transition-colors focus-within:bg-surface hover:bg-surface">
        <Search aria-hidden className="size-4 shrink-0 text-ink-soft" />
        <span className="flex min-w-0 flex-1 flex-col">
          <span className="text-xs font-medium text-mute">Search</span>
          <input
            name="q"
            type="search"
            placeholder="Job title or keyword"
            className="w-full bg-transparent text-sm font-medium text-fg placeholder:text-ink-soft focus:outline-none"
          />
        </span>
      </label>
      <div className="flex items-center gap-3 rounded-xl px-4 py-2 transition-colors focus-within:bg-surface hover:bg-surface">
        <MapPin aria-hidden className="size-4 shrink-0 text-ink-soft" />
        <span className="flex min-w-0 flex-1 flex-col">
          <span aria-hidden className="text-xs font-medium text-mute">Location</span>
          <Select
            bare
            hideLabel
            label="Location"
            name="location"
            defaultValue=""
            className="text-sm font-medium"
            options={[{ value: "", label: "Any location" }, ...LOCATIONS.map((l) => ({ value: l, label: l }))]}
          />
        </span>
      </div>
      <button
        type="submit"
        className="inline-flex h-12 items-center justify-center gap-2 rounded-xl bg-ink px-5 text-sm font-medium text-paper transition-[background-color,transform] hover:bg-ink-3 active:scale-[0.97] sm:size-12 sm:px-0"
      >
        <Search aria-hidden className="size-4" />
        <span className="sm:sr-only">Search jobs</span>
      </button>
    </Form>
  );
}
