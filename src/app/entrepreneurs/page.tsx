import { BadgeCheck, ClipboardList, Lightbulb, Rocket, Users, type LucideIcon } from "lucide-react";
import type { Metadata } from "next";
import Image from "next/image";
import planning from "@/assets/planning.jpg";
import { StartupForm } from "@/components/entrepreneurs/StartupForm";
import { PageTransition } from "@/components/ui/PageTransition";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";

export const metadata: Metadata = {
  title: "Entrepreneurs",
  description:
    "Starting a business? Tell Job Rotator where you are and what you need, from setting up and planning to finding your first staff.",
  alternates: { canonical: "/entrepreneurs" },
};

const HELP: { icon: LucideIcon; title: string; body: string; points: string[] }[] = [
  {
    icon: Lightbulb,
    title: "From idea to first step",
    body: "Talk through your idea and what it takes to get it off the ground, at the pace that suits you.",
    points: ["Registering and setting up", "A simple business plan"],
  },
  {
    icon: ClipboardList,
    title: "Getting ready to open",
    body: "Help with the pieces that come before your first customer, so nothing important is missed.",
    points: ["Funding and grants", "Branding and a website"],
  },
  {
    icon: Users,
    title: "Your first team",
    body: "When you are ready to hire, the rotation can send you qualified people, and cover when your staff need time off.",
    points: ["Post openings", "Cover through the rotation"],
  },
];

export default function EntrepreneursPage() {
  return (
    <PageTransition>
      <Container className="pt-10 pb-16 sm:pt-16">
        <div className="grid grid-cols-1 gap-10 lg:grid-cols-[minmax(0,1.05fr)_minmax(0,0.95fr)] lg:gap-14">
          <div>
            <Eyebrow>Entrepreneurs</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em] text-balance">
              Starting a business? It is your turn.
            </h1>
            <p className="mt-5 max-w-xl text-lg leading-relaxed text-ink-soft">
              Whether it is still an idea or you are already open, tell us where you are and what you need. We
              will help you take the next step.
            </p>

            <ul className="mt-10 flex flex-col gap-3">
              {HELP.map((h) => (
                <li key={h.title} className="card p-5 sm:p-6">
                  <div className="flex items-start gap-4">
                    <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-ink text-paper">
                      <h.icon aria-hidden className="size-5" />
                    </span>
                    <div className="min-w-0">
                      <h2 className="font-display text-xl font-bold tracking-[-0.03em]">{h.title}</h2>
                      <p className="mt-1.5 leading-relaxed text-ink-soft">{h.body}</p>
                      <ul className="mt-3 flex flex-wrap gap-x-4 gap-y-1.5 text-sm text-fg">
                        {h.points.map((p) => (
                          <li key={p} className="inline-flex items-center gap-1.5">
                            <BadgeCheck aria-hidden className="size-4 text-ink" />
                            {p}
                          </li>
                        ))}
                      </ul>
                    </div>
                  </div>
                </li>
              ))}
            </ul>
          </div>

          <div className="lg:sticky lg:top-28 lg:self-start">
            <div className="overflow-hidden rounded-[1.125rem] border border-line bg-paper shadow-soft">
              <div className="relative aspect-[16/7]">
                <Image src={planning} alt="" placeholder="blur" sizes="(min-width: 1024px) 560px, 100vw" className="absolute inset-0 size-full object-cover" />
                <div aria-hidden className="absolute inset-0 bg-gradient-to-t from-ink/80 via-ink/20 to-transparent" />
                <p className="absolute bottom-4 left-6 flex items-center gap-2 font-display text-xl font-bold tracking-[-0.03em] text-paper">
                  <Rocket aria-hidden className="size-5" />
                  Let us get you started
                </p>
              </div>
              <div className="p-6 sm:p-8">
                <p className="mb-6 text-ink-soft">
                  Tell us a little about your business and we will get back to you.
                </p>
                <StartupForm />
              </div>
            </div>
          </div>
        </div>
      </Container>
    </PageTransition>
  );
}
