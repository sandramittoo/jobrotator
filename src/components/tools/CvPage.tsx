import type { ReactNode, Ref } from "react";
import { skillList, type CvData } from "@/lib/cv";

/**
 * The CV itself, as the builder previews and prints it and as a company sees
 * it. It carries its own spacing, sized to its container: wrap it in an
 * element with container-type inline-size.
 */
export function CvPage({ cv, ref }: { cv: CvData; ref?: Ref<HTMLDivElement> }) {
  const skills = skillList(cv.skills);
  const experience = cv.experience.filter((x) => x.role || x.company);
  const education = cv.education.filter((x) => x.qualification || x.school);
  const contact = [cv.email, cv.phone, cv.location].filter(Boolean);
  return (
    <div ref={ref} className="aspect-[210/297] w-full bg-white p-[7%] font-sans text-[#111] [font-size:2.1cqw] print:aspect-auto print:min-h-[297mm] print:w-[210mm] print:[font-size:10pt]">
      <header className="border-b border-[#e6e3df] pb-[1.4em]">
        <h1 className="font-display text-[2.6em] leading-[1.05] font-bold tracking-[-0.04em]">
          {cv.name || <span className="text-[#bbb]">Your name</span>}
        </h1>
        {cv.headline && <p className="mt-[0.3em] text-[1.15em] text-[#545454]">{cv.headline}</p>}
        {contact.length > 0 && <p className="mt-[0.8em] text-[0.95em] text-[#545454]">{contact.join("  ·  ")}</p>}
      </header>

      {cv.summary && <CvSection title="Profile"><p className="leading-[1.55] text-[#333]">{cv.summary}</p></CvSection>}

      {experience.length > 0 && (
        <CvSection title="Experience">
          <div className="flex flex-col gap-[1em]">
            {experience.map((x, i) => (
              <div key={i}>
                <div className="flex items-baseline justify-between gap-[1em]">
                  <p className="font-medium">
                    {x.role}
                    {x.company && <span className="font-normal text-[#545454]"> · {x.company}</span>}
                  </p>
                  {x.dates && <p className="shrink-0 text-[0.9em] text-[#6b6b6b]">{x.dates}</p>}
                </div>
                {x.details && (
                  <ul className="mt-[0.4em] list-disc pl-[1.2em] leading-[1.5] text-[#333]">
                    {x.details
                      .split("\n")
                      .map((l) => l.trim())
                      .filter(Boolean)
                      .map((l, j) => (
                        <li key={j}>{l}</li>
                      ))}
                  </ul>
                )}
              </div>
            ))}
          </div>
        </CvSection>
      )}

      {education.length > 0 && (
        <CvSection title="Education">
          <div className="flex flex-col gap-[0.6em]">
            {education.map((x, i) => (
              <div key={i} className="flex items-baseline justify-between gap-[1em]">
                <p>
                  <span className="font-medium">{x.qualification}</span>
                  {x.school && <span className="text-[#545454]"> · {x.school}</span>}
                </p>
                {x.year && <p className="shrink-0 text-[0.9em] text-[#6b6b6b]">{x.year}</p>}
              </div>
            ))}
          </div>
        </CvSection>
      )}

      {skills.length > 0 && (
        <CvSection title="Skills">
          <div className="flex flex-wrap gap-[0.4em]">
            {skills.map((s) => (
              <span key={s} className="rounded-full border border-[#cdc9c3] px-[0.75em] py-[0.2em] text-[0.92em]">
                {s}
              </span>
            ))}
          </div>
        </CvSection>
      )}
    </div>
  );
}

function CvSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mt-[1.6em]">
      <h2 className="mb-[0.6em] text-[0.8em] font-medium tracking-[0.12em] text-[#8a5a00] uppercase">{title}</h2>
      {children}
    </section>
  );
}
