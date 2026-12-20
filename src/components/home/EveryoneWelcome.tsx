import {
  ArrowUpRight,
  GraduationCap,
  HandHeart,
  Layers,
  type LucideIcon,
  RefreshCw,
  Sunrise,
  Armchair,
} from "lucide-react";
import Image, { type StaticImageData } from "next/image";
import family from "@/assets/welcome-family.jpg";
import forklift from "@/assets/welcome-forklift.jpg";
import graduate from "@/assets/welcome-graduate.jpg";
import handshake from "@/assets/welcome-handshake.jpg";
import senior from "@/assets/welcome-senior.jpg";
import volunteer from "@/assets/welcome-volunteer.jpg";
import { PartnerLogo } from "@/components/partners/PartnerLogo";
import { Button } from "@/components/ui/Button";
import { programmeSponsor, type Partner } from "@/data/partners";
import { Tagline } from "@/components/ui/Tagline";
import { Container, SectionHeading } from "@/components/ui/SectionHeading";

const GROUPS: { icon: LucideIcon; title: string; body: string; photo: StaticImageData; alt: string; position?: string }[] = [
  {
    icon: GraduationCap,
    title: "Students and new graduates", photo: graduate, alt: "A smiling graduate in a cap and gown", position: "object-[50%_30%]",
    body: "No experience yet? Cover roles two months at a time. Six placements can add up to a year of experience and six references.",
  },
  {
    icon: RefreshCw,
    title: "Plug out, plug in", photo: family, alt: "A woman laughing with her elderly mother", position: "object-[50%_40%]",
    body: "Need time for family, your health or a well-earned break? We cover your role while you are away, and it is still yours when you return.",
  },
  {
    icon: Armchair,
    title: "Seniors and retirees", photo: senior, alt: "A smiling senior woman holding a folder at work", position: "object-[40%_35%]",
    body: "Flexible and part-time work that values decades of experience, at the pace you choose.",
  },
  {
    icon: HandHeart,
    title: "Volunteers", photo: volunteer, alt: "A volunteer in a volunteer sweatshirt handing out food", position: "object-[50%_30%]",
    body: "Give your time to community roles and causes you care about, and build skills and references along the way.",
  },
  {
    icon: Sunrise,
    title: "Fair-chance candidates", photo: handshake, alt: "Two people shaking hands in a bright office", position: "object-[60%_50%]",
    body: "A past record does not decide your future. We welcome you and match you with employers open to fair-chance hiring.",
  },
  {
    icon: Layers,
    title: "More than one skill", photo: forklift, alt: "A warehouse worker sitting at the wheel of a forklift", position: "object-[55%_40%]",
    body: "Your profile lists a primary, second and third skill. If one door is closed, we place you through the next.",
  },
];

/** Who Job Rotator is for: everyone at every stage, not only the obvious candidate. */
export function EveryoneWelcome() {
  return (
    <section aria-labelledby="welcome-title" className="pb-24 sm:pb-32">
      <Container>
        <div className="flex flex-col gap-6 lg:flex-row lg:items-end lg:justify-between">
          <SectionHeading
            id="welcome-title"
            eyebrow="Everyone welcome"
            index="03"
            title={<Tagline />}
            intro="Most agencies match one person to one job. Job Rotator matches every talent you have to every opportunity that fits, at every stage of life."
          />
          <div className="flex flex-wrap gap-2 self-start lg:self-auto">
            <Button href="/join">
              Create your profile
              <ArrowUpRight aria-hidden className="size-4" />
            </Button>
          </div>
        </div>

        <ul className="mt-10 grid gap-3 sm:mt-14 sm:grid-cols-2 sm:gap-4 lg:grid-cols-3">
          {GROUPS.map((g) => (
            <li
              key={g.title}
              data-spotlight=""
              className="card group relative flex flex-col overflow-hidden p-2"
            >
              <div className="relative aspect-[16/10] overflow-hidden rounded-[0.75rem]">
                <Image
                  src={g.photo}
                  alt={g.alt}
                  placeholder="blur"
                  sizes="(min-width: 1024px) 400px, (min-width: 640px) 50vw, 100vw"
                  className={`size-full object-cover transition-transform duration-700 ease-out group-hover:scale-[1.04] ${g.position ?? ""}`}
                />
              </div>
              <div className="relative px-4 pt-0 pb-5 sm:px-5">
                <span className="-mt-6 grid size-12 place-items-center rounded-full border-4 border-paper bg-ink text-paper">
                  <g.icon aria-hidden className="size-5" />
                </span>
                <h3 className="mt-3 font-display text-xl font-bold tracking-[-0.03em]">{g.title}</h3>
                <p className="mt-2 leading-relaxed text-ink-soft">{g.body}</p>
                <ProgrammeCredit title={g.title} />
              </div>
            </li>
          ))}
        </ul>
      </Container>
    </section>
  );
}

const PROGRAMMES: Record<string, Partner["programme"]> = {
  "Students and new graduates": "Students and new graduates",
  "Seniors and retirees": "Seniors and retirees",
  Volunteers: "Volunteers",
};

/** "Programme supported by" credit for sponsored programmes (sample partners). */
function ProgrammeCredit({ title }: { title: string }) {
  const sponsor = programmeSponsor(PROGRAMMES[title]);
  if (!sponsor) return null;
  return (
    <p className="mt-4 flex flex-wrap items-center gap-2 border-t border-line pt-4 text-xs text-mute">
      Programme supported by
      <PartnerLogo partner={sponsor} size="sm" />
    </p>
  );
}
