import { Check } from "lucide-react";
import type { Metadata } from "next";
import { JoinWizard } from "@/components/platform/JoinWizard";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";
import { PageTransition } from "@/components/ui/PageTransition";
import { Tagline } from "@/components/ui/Tagline";

export const metadata: Metadata = {
  title: "Create your profile",
  description:
    "Join Job Rotator with up to three skills and see your place in line for every opening that fits. Multiple talents, multiple opportunities.",
  alternates: { canonical: "/join" },
};

const POINTS = [
  "Up to three skills, plus every degree and certificate you hold",
  "See your exact place in line for every opening",
  "Offers come to you in order. No favourites, no waiting by the phone",
  "Cover roles build experience and references, two months at a time",
];

/** A small picture of what members see once they join: their place in a line. */
function LinePreview() {
  const rows = [
    {
      n: 1,
      label: "Candidate 1",
      meta: "Primary skill · Offer out",
      state: "offer",
    },
    { n: 2, label: "You", meta: "Second skill · Same city", state: "you" },
    {
      n: 3,
      label: "Candidate 3",
      meta: "Third skill · Will travel",
      state: "wait",
    },
  ];
  return (
    <figure
      aria-label="Example: you are second in line for a banquet server role"
      className="mt-10 hidden rounded-[1rem] border border-line bg-paper p-5 shadow-soft lg:block"
    >
      <figcaption className="flex items-center justify-between gap-3">
        <span>
          <span className="block font-medium text-fg">Banquet Server</span>
          <span className="block text-sm text-mute">Example line</span>
        </span>
        <span className="rounded-full bg-ink px-3 py-1 text-xs font-medium text-paper">
          You are 2nd
        </span>
      </figcaption>
      <ol aria-hidden className="mt-4 flex flex-col gap-2">
        {rows.map((r) => (
          <li
            key={r.n}
            className={
              r.state === "you"
                ? "flex items-center gap-3 rounded-xl border-2 border-ink bg-surface px-3 py-2.5"
                : r.state === "offer"
                  ? "flex items-center gap-3 rounded-xl border border-accent bg-accent-soft/50 px-3 py-2.5"
                  : "flex items-center gap-3 rounded-xl border border-line px-3 py-2.5"
            }
          >
            <span className="grid size-8 shrink-0 place-items-center rounded-full bg-ink text-sm font-medium text-paper">
              {r.n}
            </span>
            <span>
              <span className="block font-medium text-fg">{r.label}</span>
              <span className="block text-xs text-mute">{r.meta}</span>
            </span>
          </li>
        ))}
      </ol>
    </figure>
  );
}

export default function JoinPage() {
  return (
    <PageTransition>
      <Container className="pt-10 pb-12 sm:pt-16">
        <div className="grid gap-10 lg:grid-cols-[0.8fr_1.2fr] lg:gap-14">
          <div className="lg:sticky lg:top-28 lg:self-start">
            <Eyebrow>Create your profile</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(1.75rem,8.6vw,2.4rem)] leading-[0.98] sm:text-[clamp(2.4rem,5.5vw,4rem)] font-bold tracking-[-0.035em]">
              <Tagline />
            </h1>
            <p className="mt-5 max-w-md text-lg leading-relaxed text-ink-soft">
              Tell us what you can do and when you can work. We put you in line
              for everything that fits.
            </p>
            <ul className="mt-8 flex flex-col gap-3">
              {POINTS.map((p) => (
                <li key={p} className="flex items-start gap-3 text-fg">
                  <span className="mt-0.5 grid size-6 shrink-0 place-items-center rounded-full bg-ink text-paper">
                    <Check aria-hidden className="size-3.5" strokeWidth={3} />
                  </span>
                  {p}
                </li>
              ))}
            </ul>
            <LinePreview />
          </div>
          <JoinWizard />
        </div>
      </Container>
    </PageTransition>
  );
}
