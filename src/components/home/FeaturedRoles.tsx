"use client";

import { ArrowUpRight, MapPin } from "lucide-react";
import Image, { type StaticImageData } from "next/image";
import Link from "next/link";
import { ViewTransition } from "react";
import chef from "@/assets/chef.jpg";
import frontDesk from "@/assets/front-desk.jpg";
import siteCrew from "@/assets/site-crew.jpg";
import teamLaptops from "@/assets/team-laptops.jpg";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { Button } from "@/components/ui/Button";
import { Container, SectionHeading } from "@/components/ui/SectionHeading";
import { FEATURED_JOB_IDS, jobs, type Category, type Job } from "@/data/jobs";
import { formatSalary } from "@/lib/format";
import { usePostedJobs } from "@/lib/platform/postedJobs";

type Photo = { src: StaticImageData; position: string };

// One photo per sample role, keyed by job id.
const PHOTOS: Record<string, Photo> = {
  "frontend-developer-northpoint": { src: teamLaptops, position: "object-[55%_40%]" },
  "line-cook-rotational-lumen-pine": { src: chef, position: "object-[42%_40%]" },
  "site-supervisor-rotational-keystone": { src: siteCrew, position: "object-[55%_40%]" },
  "front-desk-agent-lumen-pine": { src: frontDesk, position: "object-[25%_40%]" },
};

// An opening a company paid to feature has no photo of its own, so it takes the one for its field.
const OFFICE: Photo = { src: teamLaptops, position: "object-[55%_40%]" };
const DESK: Photo = { src: frontDesk, position: "object-[25%_40%]" };
const FIELD_PHOTOS: Partial<Record<Category, Photo>> = {
  Culinary: { src: chef, position: "object-[42%_40%]" },
  Construction: { src: siteCrew, position: "object-[55%_40%]" },
  Hospitality: DESK,
  "Customer Service": DESK,
};
const photoFor = (job: Job) => PHOTOS[job.id] ?? FIELD_PHOTOS[job.category] ?? OFFICE;

const samples = FEATURED_JOB_IDS.map((id) => jobs.find((j) => j.id === id)).filter(
  (j): j is Job => Boolean(j),
);

export function FeaturedRoles() {
  // Openings companies paid to feature come first; the samples fill the rest of the row.
  const paid = usePostedJobs().filter((j) => j.featured);
  const featured = [...paid, ...samples].slice(0, samples.length);
  return (
    <section aria-labelledby="featured-title" className="pb-24 sm:pb-32">
      <Container>
        <div className="flex flex-col gap-6 sm:flex-row sm:items-end sm:justify-between">
          <SectionHeading id="featured-title" eyebrow="Featured roles" index="02" title="Roles worth a closer look." />
          <Button href="/jobs" variant="outline" className="self-start sm:self-auto">
            See all jobs
            <ArrowUpRight aria-hidden className="size-4" />
          </Button>
        </div>

        <ul className="mt-10 -mx-5 flex snap-x snap-mandatory scroll-px-5 gap-3 overflow-x-auto px-5 pb-1 [scrollbar-width:none] sm:mx-0 sm:grid sm:overflow-visible sm:px-0 sm:pb-0 [&::-webkit-scrollbar]:hidden sm:mt-12 sm:grid-cols-2 lg:grid-cols-4">
          {featured.map((job) => (
            <li key={job.id} className="w-[82%] shrink-0 snap-start sm:w-auto">
              <Link
                href={`/jobs?id=${job.id}`}
                data-spotlight
                className="card group flex h-full flex-col p-2 transition-shadow duration-300 hover:shadow-lift"
              >
                <div className="relative isolate aspect-[4/3] overflow-hidden rounded-[0.75rem] bg-taupe">
                  <Image
                    src={photoFor(job).src}
                    alt=""
                    fill
                    placeholder="blur"
                    sizes="(min-width: 1024px) 300px, (min-width: 640px) 50vw, 100vw"
                    className={`-z-10 object-cover transition-transform duration-700 ease-[cubic-bezier(0.22,1,0.36,1)] group-hover:scale-105 ${photoFor(job).position}`}
                  />
                  <div className="flex items-center justify-between gap-3 p-3">
                    <span className="rounded-full bg-white/90 px-3 py-1 text-xs font-medium backdrop-blur-md">{job.type}</span>
                    <span className="grid size-9 place-items-center rounded-full bg-white/90 backdrop-blur-md">
                      <CategoryIcon category={job.category} className="size-4" />
                    </span>
                  </div>
                </div>
                <div className="flex flex-1 flex-col px-3 pt-4 pb-3">
                <ViewTransition name={`job-title-${job.id}`} share="morph" default="none">
                  <h3 className="font-display text-[1.45rem] leading-[1.1] font-bold tracking-[-0.035em] text-balance">
                    {job.title}
                  </h3>
                </ViewTransition>
                <p className="mt-1 mb-5 text-sm text-ink-soft">{job.company}</p>
                <div className="mt-auto flex items-end justify-between gap-3 border-t border-line-strong/60 pt-4">
                  <p className="text-sm leading-relaxed text-ink-soft">
                    <span className="inline-flex items-center gap-1">
                      <MapPin aria-hidden className="size-3.5" />
                      {job.location}
                    </span>
                    {job.salary && <span className="block font-medium text-fg">{formatSalary(job.salary)}</span>}
                  </p>
                  <span
                    aria-hidden
                    className="grid size-9 shrink-0 place-items-center rounded-full border border-ink/25 transition-[background-color,color,transform] duration-300 group-hover:rotate-45 group-hover:bg-ink group-hover:text-paper"
                  >
                    <ArrowUpRight className="size-4" />
                  </span>
                </div>
                </div>
              </Link>
            </li>
          ))}
        </ul>
      </Container>
    </section>
  );
}
