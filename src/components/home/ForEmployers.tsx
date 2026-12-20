import { ArrowUpRight, BadgeCheck, FileSearch, RefreshCw, Search, type LucideIcon } from "lucide-react";
import Image, { type StaticImageData } from "next/image";
import Link from "next/link";
import handshake from "@/assets/handshake.jpg";
import shiftCrew from "@/assets/shift-crew.jpg";
import planning from "@/assets/planning.jpg";
import { Container, SectionHeading } from "@/components/ui/SectionHeading";
import { AdvertiseButton } from "@/components/payments/AdvertiseButton";
import { TalentRequestForm } from "./TalentRequestForm";

type Service = {
  icon: LucideIcon;
  tag: string;
  title: string;
  body: string;
  href: string;
  photo?: { src: StaticImageData; position: string };
};

const SERVICES: Service[] = [
  {
    icon: Search,
    tag: "Sourcing",
    title: "Find the right people",
    body: "We reach active and passive candidates through our network, job boards and referrals.",
    href: "#employers-form",
  },
  {
    icon: FileSearch,
    tag: "Screening",
    title: "Meet only good fits",
    body: "Structured interviews, skills checks and references before anyone reaches your desk.",
    href: "#employers-form",
    photo: { src: planning, position: "object-[50%_30%]" },
  },
  {
    icon: BadgeCheck,
    tag: "Placement",
    title: "Hire with support",
    body: "Offer support, paperwork and onboarding check-ins that help new hires settle in.",
    href: "#employers-form",
    photo: { src: handshake, position: "object-[60%_50%]" },
  },
  {
    icon: RefreshCw,
    tag: "Rotation",
    title: "Workforce rotation and temporary staffing",
    body: "Flexible crews for seasonal peaks, projects and cover, rotated as your needs change.",
    href: "/hire",
    photo: { src: shiftCrew, position: "object-[50%_12%]" },
  },
];

const STEPS = ["A recruiter reviews your request", "We talk through the role", "You receive a screened shortlist"];

export function ForEmployers() {
  return (
    <section id="employers" aria-labelledby="employers-title" className="scroll-mt-24 pb-24 sm:pb-32">
      <Container>
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,0.95fr)_minmax(0,1.05fr)]">
          {/* Left: heading and services */}
          <div className="flex flex-col">
            <SectionHeading
              id="employers-title"
              eyebrow="For corporations"
              index="04"
              title="Quickly build the team your work needs."
              intro="From a single key hire to a rotating seasonal crew, we handle the search so you can stay focused on running your business."
            />

            <div className="mt-10 -mx-5 flex snap-x snap-mandatory scroll-px-5 gap-3 overflow-x-auto px-5 pb-1 [scrollbar-width:none] sm:mx-0 sm:grid sm:overflow-visible sm:px-0 sm:pb-0 [&::-webkit-scrollbar]:hidden sm:grid-cols-2 lg:mt-auto lg:pt-10">
              {SERVICES.map((service) => (
                <ServiceCard key={service.tag} service={service} />
              ))}
            </div>
          </div>

          {/* Right: request talent */}
          <div id="employers-form" className="flex scroll-mt-24 flex-col rounded-[1.125rem] bg-taupe p-3 sm:rounded-[0.875rem]">
            <div className="flex flex-wrap items-start justify-between gap-4 p-4 sm:p-6">
              <div>
                <h3 className="font-display text-[clamp(1.6rem,2.6vw,2.1rem)] leading-tight font-bold tracking-[-0.035em]">
                  Request talent
                </h3>
                <p className="mt-1 text-sm text-ink-soft">Tell us who you need. We will take it from there.</p>
              </div>
              <AdvertiseButton size="sm" label="Or advertise a role" />
            </div>
            <ol className="flex flex-wrap gap-2 px-4 pb-4 sm:px-6">
              {STEPS.map((step, i) => (
                <li key={step} className="inline-flex items-center gap-2 rounded-full bg-paper/60 py-1 pr-3 pl-1 text-xs font-medium">
                  <span className="grid size-5 place-items-center rounded-full bg-ink text-xs text-paper">{i + 1}</span>
                  {step}
                </li>
              ))}
            </ol>
            <div className="mt-auto rounded-[1rem] bg-paper p-5 sm:p-7">
              <TalentRequestForm />
            </div>
          </div>
        </div>
      </Container>
    </section>
  );
}

function ServiceCard({ service }: { service: Service }) {
  const { photo } = service;
  if (!photo) {
    return (
      <article data-spotlight className="card flex min-h-56 flex-col p-5 sm:min-h-60 w-[82%] shrink-0 snap-start sm:w-auto">
        <div className="flex items-center justify-between">
          <span className="rounded-full border border-line-strong px-3 py-1 text-xs font-medium">{service.tag}</span>
          <span className="grid size-9 place-items-center rounded-full bg-paper">
            <service.icon aria-hidden className="size-4" />
          </span>
        </div>
        <h3 className="mt-auto pt-8 font-display text-xl leading-tight font-bold tracking-[-0.03em]">{service.title}</h3>
        <p className="mt-2 text-sm leading-relaxed text-ink-soft">{service.body}</p>
      </article>
    );
  }
  return (
    <Link
      href={service.href}
      data-spotlight="dark"
      className="group relative isolate flex min-h-56 flex-col overflow-hidden rounded-[1rem] bg-ink p-5 text-white sm:min-h-60 w-[82%] shrink-0 snap-start sm:w-auto"
    >
      <Image
        src={photo.src}
        alt=""
        fill
        placeholder="blur"
        sizes="(min-width: 1024px) 300px, (min-width: 640px) 50vw, 100vw"
        className={`-z-10 object-cover transition-transform duration-700 ease-[cubic-bezier(0.22,1,0.36,1)] group-hover:scale-105 ${photo.position}`}
      />
      <div aria-hidden className="absolute inset-0 -z-10 bg-[linear-gradient(0deg,rgb(20_18_16/0.85)_12%,rgb(20_18_16/0.1)_72%)]" />
      <div className="flex items-center justify-between">
        <span className="rounded-full border border-white/50 bg-black/10 px-3 py-1 text-xs font-medium backdrop-blur-sm">{service.tag}</span>
        <service.icon aria-hidden className="size-4" />
      </div>
      <div className="mt-auto flex items-end justify-between gap-3 pt-8">
        <div className="min-w-0">
          <h3 className="font-display text-xl leading-tight font-bold tracking-[-0.03em] text-balance">{service.title}</h3>
          <p className="mt-1.5 text-sm leading-relaxed text-white/80">{service.body}</p>
        </div>
        <span className="grid size-9 shrink-0 place-items-center rounded-full border border-white/60 transition-transform duration-300 group-hover:rotate-45">
          <ArrowUpRight aria-hidden className="size-4" />
        </span>
      </div>
    </Link>
  );
}
