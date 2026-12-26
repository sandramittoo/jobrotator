"use client";

import { Check, FileDown, Plus, Trash2 } from "lucide-react";
import { useEffect, useRef, useState, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { Input, Textarea } from "@/components/ui/fields";
import { CvPage } from "./CvPage";
import {
  emptyCv,
  emptyEducation,
  emptyExperience,
  readCv,
  writeCv,
  type CvData,
  type CvEducation,
  type CvExperience,
} from "@/lib/cv";

export function CvBuilder() {
  // Only mounted in the browser (the tool is loaded with ssr: false), so reading storage here is safe.
  const [cv, setCv] = useState<CvData>(() => readCv() ?? emptyCv);
  const [savedAt, setSavedAt] = useState<number | null>(null);
  const pageRef = useRef<HTMLDivElement>(null);
  const loaded = useRef(cv);

  // Autosave shortly after typing stops (not on open, before anything has changed).
  useEffect(() => {
    if (cv === loaded.current) return;
    const t = setTimeout(() => {
      writeCv(cv);
      setSavedAt(Date.now());
    }, 400);
    return () => clearTimeout(t);
  }, [cv]);

  const set = <K extends keyof CvData>(key: K, value: CvData[K]) => setCv((c) => ({ ...c, [key]: value }));

  function updateItem<T extends CvExperience | CvEducation>(key: "experience" | "education", i: number, patch: Partial<T>) {
    setCv((c) => ({ ...c, [key]: (c[key] as T[]).map((item, j) => (j === i ? { ...item, ...patch } : item)) }));
  }

  function clearAll() {
    if (window.confirm("Clear your CV? This removes it from this device.")) {
      writeCv(null);
      setCv(emptyCv);
    }
  }

  /** Prints only the CV page, through a hidden iframe that reuses the site's styles. */
  function saveAsPdf() {
    const page = pageRef.current;
    if (!page) return;
    const trigger = document.activeElement as HTMLElement | null;
    const frame = document.createElement("iframe");
    frame.setAttribute("aria-hidden", "true");
    frame.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0";
    document.body.appendChild(frame);
    const styles = [...document.querySelectorAll('link[rel="stylesheet"], style')].map((n) => n.outerHTML).join("");
    const doc = frame.contentDocument!;
    doc.open();
    doc.write(
      `<!doctype html><html class="${document.documentElement.className}"><head><title>${escapeHtml(cv.name || "CV")}</title>${styles}<style>@page{size:A4;margin:0}html,body{margin:0;background:#fff}</style></head><body>${page.outerHTML}</body></html>`,
    );
    doc.close();
    frame.onload = () => {
      frame.contentWindow?.focus();
      frame.contentWindow?.print();
      // Hand focus back so keyboard users stay in the builder (Escape still closes it).
      trigger?.focus();
      setTimeout(() => frame.remove(), 1000);
    };
  }

  return (
    <div className="grid min-h-full grid-cols-1 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.05fr)]">
      {/* Form */}
      <div className="px-5 py-8 sm:px-8 lg:py-10">
        <div className="mx-auto flex max-w-xl flex-col gap-8">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <p className="flex items-center gap-1.5 text-sm text-ink-soft" aria-live="polite">
              {savedAt ? (
                <>
                  <Check aria-hidden className="size-3.5" /> Saved on this device
                </>
              ) : (
                "Your CV saves on this device as you type"
              )}
            </p>
            <div className="flex gap-2">
              <Button variant="outline" size="sm" onClick={clearAll}>
                Clear
              </Button>
              <Button size="sm" onClick={saveAsPdf} disabled={!cv.name.trim()}>
                <FileDown aria-hidden className="size-4" />
                Save as PDF
              </Button>
            </div>
          </div>

          <Group title="About you">
            <div className="grid gap-4 sm:grid-cols-2">
              <Input label="Full name" value={cv.name} onChange={(e) => set("name", e.target.value)} autoComplete="name" />
              <Input
                label="Headline"
                optional
                placeholder="e.g. Front-end developer"
                value={cv.headline}
                onChange={(e) => set("headline", e.target.value)}
              />
              <Input label="Email" optional type="email" value={cv.email} onChange={(e) => set("email", e.target.value)} autoComplete="email" />
              <Input label="Phone" optional type="tel" value={cv.phone} onChange={(e) => set("phone", e.target.value)} autoComplete="tel" />
              <Input
                label="Location"
                optional
                placeholder="e.g. Toronto, ON"
                value={cv.location}
                onChange={(e) => set("location", e.target.value)}
                fieldClassName="sm:col-span-2"
              />
            </div>
            <Textarea
              label="Summary"
              optional
              rows={3}
              placeholder="Two or three lines on who you are and what you are looking for"
              value={cv.summary}
              onChange={(e) => set("summary", e.target.value)}
            />
          </Group>

          <Group
            title="Experience"
            action={
              cv.experience.length < 6 && (
                <AddButton onClick={() => set("experience", [...cv.experience, { ...emptyExperience }])}>Add role</AddButton>
              )
            }
          >
            {cv.experience.map((x, i) => (
              <Item key={i} onRemove={cv.experience.length > 1 ? () => set("experience", cv.experience.filter((_, j) => j !== i)) : undefined} label={`role ${i + 1}`}>
                <div className="grid gap-4 sm:grid-cols-2">
                  <Input label="Role" value={x.role} onChange={(e) => updateItem<CvExperience>("experience", i, { role: e.target.value })} />
                  <Input label="Company" value={x.company} onChange={(e) => updateItem<CvExperience>("experience", i, { company: e.target.value })} />
                  <Input
                    label="Dates"
                    placeholder="e.g. 2023 to present"
                    value={x.dates}
                    onChange={(e) => updateItem<CvExperience>("experience", i, { dates: e.target.value })}
                    fieldClassName="sm:col-span-2"
                  />
                </div>
                <Textarea
                  label="What you did"
                  optional
                  rows={3}
                  placeholder="One point per line"
                  value={x.details}
                  onChange={(e) => updateItem<CvExperience>("experience", i, { details: e.target.value })}
                />
              </Item>
            ))}
          </Group>

          <Group
            title="Education"
            action={
              cv.education.length < 4 && (
                <AddButton onClick={() => set("education", [...cv.education, { ...emptyEducation }])}>Add</AddButton>
              )
            }
          >
            {cv.education.map((x, i) => (
              <Item key={i} onRemove={cv.education.length > 1 ? () => set("education", cv.education.filter((_, j) => j !== i)) : undefined} label={`education ${i + 1}`}>
                <div className="grid gap-4 sm:grid-cols-[1fr_1fr_8rem]">
                  <Input label="Qualification" value={x.qualification} onChange={(e) => updateItem<CvEducation>("education", i, { qualification: e.target.value })} />
                  <Input label="School" value={x.school} onChange={(e) => updateItem<CvEducation>("education", i, { school: e.target.value })} />
                  <Input label="Year" value={x.year} onChange={(e) => updateItem<CvEducation>("education", i, { year: e.target.value })} />
                </div>
              </Item>
            ))}
          </Group>

          <Group title="Skills">
            <Input
              label="Skills"
              hint="Separate with commas"
              placeholder="e.g. Customer service, Excel, Food safety"
              value={cv.skills}
              onChange={(e) => set("skills", e.target.value)}
            />
          </Group>
        </div>
      </div>

      {/* Live preview */}
      <div className="border-t border-line bg-surface px-5 py-8 sm:px-8 lg:border-t-0 lg:border-l lg:py-10">
        <div className="sticky top-6">
          <p className="mb-4 text-sm font-medium text-ink-soft">Live preview</p>
          <div className="@container mx-auto max-w-[620px]">
            <div className="overflow-hidden rounded-xl shadow-lift">
              <CvPage ref={pageRef} cv={cv} />
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

function Group({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <section className="flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <h3 className="font-display text-xl font-bold tracking-[-0.03em]">{title}</h3>
        {action}
      </div>
      {children}
    </section>
  );
}

function Item({ children, onRemove, label }: { children: ReactNode; onRemove?: () => void; label: string }) {
  return (
    <div className="relative flex flex-col gap-4 rounded-[0.875rem] bg-surface p-4 sm:p-5">
      {children}
      {onRemove && (
        <button
          type="button"
          onClick={onRemove}
          aria-label={`Remove ${label}`}
          className="absolute top-3 right-3 grid size-8 place-items-center rounded-full text-ink-soft transition-colors hover:bg-paper hover:text-danger"
        >
          <Trash2 aria-hidden className="size-4" />
        </button>
      )}
    </div>
  );
}

function AddButton({ onClick, children }: { onClick: () => void; children: ReactNode }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="inline-flex items-center gap-1.5 rounded-full border border-line-strong px-3 py-1.5 text-sm font-medium transition-colors hover:border-ink"
    >
      <Plus aria-hidden className="size-3.5" />
      {children}
    </button>
  );
}

function escapeHtml(s: string) {
  return s.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);
}
