import Image, { type StaticImageData } from "next/image";
import type { ReactNode } from "react";
import builder from "@/assets/collage-builder.jpg";
import forklift from "@/assets/collage-forklift.jpg";
import graduate from "@/assets/collage-graduate.jpg";
import nurse from "@/assets/collage-nurse.jpg";
import senior from "@/assets/collage-senior.jpg";
import volunteer from "@/assets/collage-volunteer.jpg";
import chef from "@/assets/collage-chef.jpg";
import foodbank from "@/assets/collage-foodbank.jpg";
import office from "@/assets/collage-office.jpg";
import { LogoMark } from "@/components/layout/Logo";
import { Tagline } from "@/components/ui/Tagline";

type Tile = { src: StaticImageData; alt: string };

// Three columns of people, each scrolled slowly in turn: the rotation, made visible.
const COLUMNS: Tile[][] = [
  [
    { src: builder, alt: "A construction worker in a yellow hard hat" },
    { src: chef, alt: "A chef plating food in a restaurant kitchen" },
    { src: senior, alt: "A smiling senior woman holding a folder" },
  ],
  [
    { src: graduate, alt: "A graduate in a cap and gown" },
    { src: forklift, alt: "A warehouse worker on a forklift" },
    { src: office, alt: "A smiling woman in a blazer at her office" },
  ],
  [
    { src: nurse, alt: "A nurse in blue scrubs" },
    { src: foodbank, alt: "Volunteers beside a food supplies van" },
    { src: volunteer, alt: "A volunteer handing out food" },
  ],
];

/**
 * Split layout for sign in and sign up: the form on the left and, on wide
 * screens, a full-bleed wall of the people Job Rotator is for, slowly
 * rotating, with the message set over a royal blue fade. It fills the
 * screen height so the page never ends in empty space.
 */
export function AuthLayout({
  children,
  panelTitle = <Tagline />,
  panelBody = "Every skill you have, matched to every opening that fits.",
}: {
  children: ReactNode;
  panelTitle?: ReactNode;
  panelBody?: string;
}) {
  return (
    <div className="mx-auto grid w-full max-w-[1320px] grid-cols-1 gap-6 px-5 pt-6 pb-10 sm:px-8 sm:pt-8 lg:min-h-[calc(100dvh-7rem)] lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] lg:gap-10">
      <div className="flex animate-rise flex-col justify-center py-4 lg:py-8">
        <div className="mx-auto w-full max-w-md">{children}</div>
      </div>

      <aside className="relative hidden min-h-[36rem] animate-rise overflow-hidden rounded-[0.875rem] bg-ink [animation-delay:80ms] lg:block">
        {/* The wall: columns slide past each other, alternating direction. */}
        <div aria-hidden className="absolute -inset-y-8 inset-x-0 grid grid-cols-3 gap-2.5 px-2.5">
          {COLUMNS.map((col, c) => (
            <div key={c} className="relative overflow-hidden">
              <div
                className={c === 1 ? "rotate-col rotate-col--down" : "rotate-col"}
                style={{ animationDuration: `${[46, 54, 50][c]}s` }}
              >
                {[...col, ...col].map((t, i) => (
                  <div key={i} className="relative mb-2.5 aspect-[3/4] overflow-hidden rounded-[0.875rem]">
                    <Image src={t.src} alt="" placeholder="blur" sizes="240px" className="absolute inset-0 size-full object-cover" />
                  </div>
                ))}
              </div>
            </div>
          ))}
        </div>

        {/* Royal blue fade that carries the message. */}
        <div
          aria-hidden
          className="pointer-events-none absolute inset-0 bg-[linear-gradient(to_top,rgb(27_58_154)_8%,rgb(27_58_154/0.92)_30%,rgb(27_58_154/0.25)_62%,transparent_80%)]"
        />
        <div aria-hidden className="pointer-events-none absolute inset-x-0 top-0 h-24 bg-gradient-to-b from-ink/50 to-transparent" />

        <div className="absolute top-6 right-6 flex items-center gap-2.5 rounded-full bg-white/95 py-1.5 pr-4 pl-1.5 text-sm text-fg shadow-pop">
          <span className="grid size-7 place-items-center rounded-full bg-accent text-xs font-semibold">1</span>
          <span>
            <span className="font-medium">1st in line</span>
            <span className="text-ink-soft"> · Line Cook cover</span>
          </span>
        </div>

        <div className="on-ink absolute inset-x-0 bottom-0 p-10 text-paper">
          <span className="inline-flex items-center gap-2 font-display text-sm font-bold tracking-[-0.02em]">
            <LogoMark spin className="size-5 text-paper" />
            Job Rotator
          </span>
          <p className="mt-4 max-w-md font-display text-[clamp(2rem,3vw,2.75rem)] leading-[1.02] font-bold tracking-[-0.035em]">
            {panelTitle}
          </p>
          <p className="mt-3 max-w-sm text-white/80">{panelBody}</p>
          <p className="mt-6 flex items-center gap-2 text-sm text-white/75">
            <span className="h-px w-8 bg-accent" />
            Offered in order. Never by favourites.
          </p>
        </div>
      </aside>
    </div>
  );
}

export function AuthHeading({ eyebrow, title, children }: { eyebrow?: string; title: string; children?: ReactNode }) {
  return (
    <div>
      {eyebrow && <p className="text-sm font-medium text-ink">{eyebrow}</p>}
      <h1 className="mt-1 font-display text-[clamp(2.2rem,5vw,3rem)] leading-[1] font-bold tracking-[-0.035em]">{title}</h1>
      {children && <p className="mt-3 text-ink-soft">{children}</p>}
    </div>
  );
}
