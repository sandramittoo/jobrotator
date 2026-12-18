import { ArrowUpRight, Lightbulb, MessagesSquare, ShieldCheck, Target, type LucideIcon } from "lucide-react";
import Image from "next/image";
import team from "@/assets/team.jpg";
import { Container, SectionHeading } from "@/components/ui/SectionHeading";

const VALUES: { icon: LucideIcon; title: string; body: string }[] = [
  {
    icon: Lightbulb,
    title: "Innovation",
    body: "We keep looking for better ways to match people with work, from how we search to how we follow up.",
  },
  {
    icon: Target,
    title: "Commitment",
    body: "We stay with candidates and employers past the offer, because a good placement is one that lasts.",
  },
  {
    icon: ShieldCheck,
    title: "Accountability",
    body: "We own our recommendations and our promises, and we tell you plainly when something changes.",
  },
  {
    icon: MessagesSquare,
    title: "Effective communication",
    body: "Clear, honest and timely updates at every step, so nobody is left wondering where things stand.",
  },
];

export function About() {
  return (
    <section id="about" aria-labelledby="about-title" className="scroll-mt-24 pb-24 sm:pb-32">
      <Container>
        <div className="grid grid-cols-1 gap-10 lg:grid-cols-[minmax(0,0.85fr)_minmax(0,1.15fr)] lg:gap-12">
          <div className="flex flex-col justify-between gap-8">
          <SectionHeading id="about-title" eyebrow="About Job Rotator" index="05" title="Everyone should get a turn." />
          <div className="space-y-4 text-lg leading-relaxed text-pretty text-ink-soft">
            <p>
              Job Rotator exists to connect talent with opportunity. We work alongside candidates and
              employers to make every placement a good fit, for the person and for the business.
            </p>
            <p>
              Careers rarely move in a straight line. We help people take the next step, and help
              businesses build teams that can flex as their work changes.
            </p>
          </div>
          </div>
          <div className="relative isolate min-h-[300px] overflow-hidden rounded-[1rem] bg-taupe sm:min-h-[440px]">
            <Image
              src={team}
              alt="A group of smiling professionals standing together in a bright office"
              fill
              placeholder="blur"
              sizes="(min-width: 1024px) 700px, 100vw"
              className="-z-10 object-cover object-[60%_40%]"
            />
            <span className="absolute top-4 left-4 rounded-full bg-white/90 px-3 py-1.5 text-xs font-medium backdrop-blur-md">
              People first
            </span>
          </div>
        </div>

        <ul className="mt-10 -mx-5 flex snap-x snap-mandatory scroll-px-5 gap-3 overflow-x-auto px-5 pb-1 [scrollbar-width:none] sm:mx-0 sm:grid sm:overflow-visible sm:px-0 sm:pb-0 [&::-webkit-scrollbar]:hidden sm:mt-14 sm:gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {VALUES.map((v, i) => (
            <li
              key={v.title}
              data-spotlight={i === 0 ? "dark" : ""}
              className={
                i === 0
                  ? "on-ink relative overflow-hidden rounded-[1rem] bg-ink p-6 text-paper sm:p-7 w-[82%] shrink-0 snap-start sm:w-auto"
                  : "card p-6 sm:p-7 w-[82%] shrink-0 snap-start sm:w-auto"
              }
            >
              <v.icon aria-hidden className={i === 0 ? "size-6 text-paper" : "size-6 text-fg"} />
              <h3 className="mt-5 font-display text-xl font-bold tracking-[-0.03em] lg:mt-10">{v.title}</h3>
              <p className={i === 0 ? "mt-2 leading-relaxed text-white/75" : "mt-2 leading-relaxed text-ink-soft"}>
                {v.body}
              </p>
            </li>
          ))}
        </ul>

        <figure className="mt-3 grid grid-cols-1 items-center gap-8 rounded-[1rem] bg-taupe p-6 sm:p-10 md:grid-cols-[auto_minmax(0,1fr)] md:gap-12">
          <div className="flex items-center gap-4 md:flex-col md:items-start">
            {/* A monogram stands in for a portrait. */}
            <span
              aria-hidden
              className="grid size-20 shrink-0 place-items-center rounded-full bg-accent font-display text-2xl font-bold tracking-[-0.04em] text-fg sm:size-24 sm:text-3xl"
            >
              SM
            </span>
            <figcaption>
              <span className="block font-medium">Sandra Mittoo</span>
              <span className="block text-sm text-ink-soft">Chief Executive Officer</span>
            </figcaption>
          </div>
          <div>
            <p className="text-sm font-medium text-ink-soft">Leadership</p>
            <p className="mt-3 font-display text-[clamp(1.5rem,2.8vw,2.25rem)] leading-[1.15] font-normal tracking-[-0.035em] text-balance">
              Job Rotator is led by Chief Executive Officer Sandra Mittoo, and every placement is
              guided by the four values above.
            </p>
            <a
              href="#contact"
              className="mt-6 inline-flex items-center gap-1.5 text-sm font-medium underline-offset-4 hover:underline"
            >
              Get in touch with the team
              <ArrowUpRight aria-hidden className="size-3.5" />
            </a>
          </div>
        </figure>
      </Container>
    </section>
  );
}
