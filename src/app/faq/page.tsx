import { ChevronDown } from "lucide-react";
import type { Metadata } from "next";
import Link from "next/link";
import { QuestionBubbles } from "@/components/illustrations/Spots";
import { PageTransition } from "@/components/ui/PageTransition";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";

export const metadata: Metadata = {
  title: "Questions and answers",
  description: "How the Job Rotator line works, what a contract buyout is, who sees your details and more.",
  alternates: { canonical: "/faq" },
};

const GROUPS: { title: string; items: { q: string; a: string }[] }[] = [
  {
    title: "For people looking for work",
    items: [
      {
        q: "How does the line work?",
        a: "When an opening matches one of your skills, you join its line automatically. The order is set by skill match first (primary, then second, then third), then whether you live in the same city, then who has waited longest since their last placement. When it is your turn, the opening is offered to you.",
      },
      {
        q: "Do I need to apply for jobs?",
        a: "No. Keep your profile up to date and offers come to you in order. You can also browse the job board at any time.",
      },
      {
        q: "How long do I have to answer an offer?",
        a: "Up to two days for work that starts later, and as little as two hours for same-day cover, such as when someone calls in sick. Your offer shows exactly how long you have.",
      },
      {
        q: "What happens if I say no?",
        a: "Nothing bad. Passing never counts against you. The offer moves to the next person and you keep your place for everything else.",
      },
      {
        q: "Why do you ask for three skills?",
        a: "Most agencies match one person to one job. With up to three skills, if there is nothing in your main field you can still be placed through your second or third skill. Multiple talents, multiple opportunities.",
      },
      {
        q: "Does paying for a different plan move me up the line?",
        a: "Never. Plans are priced by stage of life. Everyone in the same situation gets the same place, whatever they pay.",
      },
      {
        q: "Do I need certificates?",
        a: "Only for openings that require them, such as Food Handler or Working at Heights. Add them to your profile with proof, and we tell you if a certificate would open more doors.",
      },
      {
        q: "What is a contract buyout?",
        a: "While you rotate you are contracted through Job Rotator. If an employer wants to keep you permanently, they can buy out that contract. If you accept, every dollar of the buyout is paid to you as startup money for your new job.",
      },
      {
        q: "Can I take a break?",
        a: "Yes. Pause your profile at any time and you receive no offers until you switch back on.",
      },
    ],
  },
  {
    title: "For corporations",
    items: [
      {
        q: "How do I post an opening?",
        a: "Register your company for free, then post an opening with its dates, pay and requirements. It goes live at once and is offered to the best-matched person in line.",
      },
      {
        q: "How quickly can I get same-day cover?",
        a: "Use Need cover today. The first person in line is offered it straight away with a short time to answer, and if they pass it moves to the next person.",
      },
      {
        q: "Can I choose who I want?",
        a: "For a rotation role, yes: read each person's skills and resume, accept the people you want in the group, and turns then go to whoever has waited longest. For cover and other one-off roles, the order is set by clear rules so it moves fast and nobody is skipped for who they are. You see someone's name and resume once they are offered the work or apply, and their contact details once they say yes.",
      },
      {
        q: "How do I hire someone permanently?",
        a: "From your dashboard, open Your people and choose Request buyout. You set the amount; if they accept, it is paid to them as startup money.",
      },
    ],
  },
  {
    title: "Privacy and trust",
    items: [
      {
        q: "Who can see my details?",
        a: "Employers see your match, not your name, until you accept their offer. Optional details such as being a student, a senior or looking for a fair chance are never shown to employers and never change your place in line.",
      },
      {
        q: "How do you check certificates?",
        a: "You upload proof, such as a PDF or a clear photo, and the Job Rotator team checks it before your first placement. Checked certificates show a tick on your profile.",
      },
    ],
  },
];

export default function FaqPage() {
  const schema = {
    "@context": "https://schema.org",
    "@type": "FAQPage",
    mainEntity: GROUPS.flatMap((g) =>
      g.items.map((i) => ({ "@type": "Question", name: i.q, acceptedAnswer: { "@type": "Answer", text: i.a } })),
    ),
  };
  return (
    <PageTransition>
      <Container className="pt-10 pb-16 sm:pt-16">
        <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: JSON.stringify(schema) }} />
        <div className="grid gap-10 lg:grid-cols-[minmax(0,0.8fr)_minmax(0,1.2fr)] lg:gap-16">
          <div className="lg:sticky lg:top-28 lg:self-start">
            <Eyebrow>FAQ</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em]">
              Questions and answers.
            </h1>
            <p className="mt-5 max-w-md text-lg leading-relaxed text-ink-soft">
              Job Rotator works differently from a regular agency. Here is how.
            </p>
            <p className="mt-6 text-ink-soft">
              Something not covered?{" "}
              <Link href="/#contact" className="font-medium text-ink underline underline-offset-4">
                Ask us
              </Link>
              .
            </p>
            <QuestionBubbles className="mt-10 hidden w-64 lg:block" />
          </div>
          <div className="flex flex-col gap-10">
            {GROUPS.map((g) => (
              <section key={g.title} aria-label={g.title}>
                <h2 className="font-display text-2xl font-bold tracking-[-0.03em]">{g.title}</h2>
                <div className="card mt-4 divide-y divide-line overflow-hidden">
                  {g.items.map((i) => (
                    <details key={i.q} className="group">
                      <summary className="flex cursor-pointer list-none items-center justify-between gap-4 px-5 py-4 font-medium text-fg transition-colors hover:bg-surface/60 sm:px-6 [&::-webkit-details-marker]:hidden">
                        {i.q}
                        <ChevronDown aria-hidden className="size-5 shrink-0 text-ink-soft transition-transform duration-200 group-open:rotate-180" />
                      </summary>
                      <p className="px-5 pb-5 leading-relaxed text-ink-soft sm:px-6">{i.a}</p>
                    </details>
                  ))}
                </div>
              </section>
            ))}
          </div>
        </div>
      </Container>
    </PageTransition>
  );
}
