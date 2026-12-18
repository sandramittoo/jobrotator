import { Info } from "lucide-react";
import type { ReactNode } from "react";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";
import { PageTransition } from "@/components/ui/PageTransition";
import { LEGAL_UPDATED } from "@/lib/site";

/** Shared layout for the Privacy Policy and Terms: a readable column with a contents list. */
export function LegalPage({
  eyebrow,
  title,
  intro,
  sections,
}: {
  eyebrow: string;
  title: string;
  intro: ReactNode;
  sections: { id: string; title: string; body: ReactNode }[];
}) {
  const updated = new Intl.DateTimeFormat("en-CA", { dateStyle: "long", timeZone: "UTC" }).format(
    new Date(`${LEGAL_UPDATED}T00:00:00Z`),
  );
  return (
    <PageTransition>
      <Container className="pt-10 pb-16 sm:pt-16">
        <Eyebrow>{eyebrow}</Eyebrow>
        <h1 className="mt-5 max-w-3xl font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em]">
          {title}
        </h1>
        <p className="mt-4 text-sm text-mute">Last updated {updated}</p>
        <p className="mt-6 flex max-w-3xl items-start gap-2.5 rounded-xl border border-accent/40 bg-accent-soft px-4 py-3 text-sm text-fg">
          <Info aria-hidden className="mt-0.5 size-4 shrink-0 text-accent-deep" />
          Draft for review. Job Rotator&apos;s legal advisor will confirm this wording before the platform opens to
          the public.
        </p>
        <div className="mt-10 grid gap-10 lg:grid-cols-[14rem_minmax(0,1fr)] lg:gap-16">
          <nav aria-label="On this page" className="lg:sticky lg:top-28 lg:self-start">
            <p className="text-xs font-semibold tracking-[0.06em] text-mute uppercase">On this page</p>
            <ol className="mt-3 flex flex-col gap-2 text-sm">
              {sections.map((s, i) => (
                <li key={s.id}>
                  <a href={`#${s.id}`} className="text-ink-soft underline-offset-4 hover:text-ink hover:underline">
                    {i + 1}. {s.title}
                  </a>
                </li>
              ))}
            </ol>
          </nav>
          <div className="max-w-3xl">
            <div className="text-lg leading-relaxed text-ink-soft">{intro}</div>
            {sections.map((s, i) => (
              <section key={s.id} id={s.id} aria-labelledby={`${s.id}-title`} className="scroll-mt-28 border-t border-line pt-8 mt-8 first-of-type:mt-10">
                <h2 id={`${s.id}-title`} className="font-display text-2xl font-bold tracking-[-0.03em]">
                  {i + 1}. {s.title}
                </h2>
                <div className="legal-body mt-4 flex flex-col gap-3 leading-relaxed text-ink-soft">{s.body}</div>
              </section>
            ))}
          </div>
        </div>
      </Container>
    </PageTransition>
  );
}
