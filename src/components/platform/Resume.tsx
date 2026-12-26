"use client";

import { FileText, LoaderCircle, Mail, Phone, Trash2, Upload } from "lucide-react";
import { useState } from "react";
import { FileButton } from "@/components/files/FileButton";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { Switch } from "@/components/ui/Switch";
import { emptyCv, type CvData } from "@/lib/cv";
import { shortDate } from "@/lib/platform/format";
import { applicantCv, deleteResume, ownResume, saveResume, setResumeOnCard, useApplicants } from "@/lib/platform/remote";
import type { ResumeMeta } from "@/lib/platform/types";
import { CV_ACCEPT, validateCv } from "@/lib/schemas";
import { errorText, useSave } from "@/lib/useSave";
import { BuiltCv } from "./BuiltCv";
import { Chip, Panel, PanelTitle } from "./ui";

/** Older applications can carry a CV filled in on the site instead of a file; it opens in a window on this page. */
function BuiltCvButton({ whose, cv }: { whose: string; cv: Partial<CvData> }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="sm" variant="outline" aria-label={`View resume: ${whose}`} onClick={() => setOpen(true)}>
        <FileText aria-hidden className="size-3.5" />
        View resume
      </Button>
      <Modal open={open} onClose={() => setOpen(false)} title={whose} description="Filled in on Job Rotator">
        <div className="@container overflow-hidden rounded-xl border border-line">
          <BuiltCv cv={{ ...emptyCv, ...cv }} />
        </div>
      </Modal>
    </>
  );
}

/** Whether the member's card opens their resume. Saves as soon as it is pressed; the same switch is on the profile and beside the card. */
export function ResumeOnCardSwitch({ onCard }: { onCard: boolean }) {
  const { save, busy, error } = useSave();
  return (
    <div className="flex flex-col gap-3">
      <Switch
        label="Show my resume on my card"
        hint={
          onCard
            ? "Anyone with your QR code or card link can open it and see everything in it."
            : "Only companies you are in line with can open it."
        }
        checked={onCard}
        busy={busy}
        onChange={(on) => save(() => setResumeOnCard(on), { done: on ? "Your card shows your resume now." : "Your resume is off your card." })}
      />
      {error && <FormMessage status="error" message={error} />}
    </div>
  );
}

/** The member's own resume on their profile: add one, look at it, replace it or remove it. */
export function ResumePanel({ resume }: { resume: ResumeMeta | null }) {
  const { save, busy, busyWith, error, setError } = useSave();

  function upload(file: File | undefined) {
    if (!file) return;
    const problem = validateCv(file);
    if (problem) return setError(problem);
    void save(() => saveResume(file), {
      key: "upload",
      done: resume ? "Your new resume is saved." : "Your resume is saved, and your card shows it.",
    });
  }

  return (
    <Panel>
      <PanelTitle id="resume-title">Your resume</PanelTitle>
      <p className="-mt-2 mb-5 max-w-2xl text-ink-soft">
        A company can open it when you are in line for its rotation group, when you apply to its role, or when it offers you work.
        They see everything in the file, including any phone number or address you put there.
      </p>
      {resume && (
        <div className="mb-5 rounded-xl border border-line bg-tint px-4 py-3">
          <div className="flex flex-wrap items-center gap-3">
            <FileText aria-hidden className="size-5 shrink-0" />
            <span className="min-w-0 flex-1 basis-40 text-sm">
              <span className="block truncate font-medium text-fg">{resume.name}</span>
              <span className="block text-mute">Added {shortDate(resume.uploadedAt, true)}</span>
            </span>
            <FileButton file={{ title: "Your resume", name: resume.name, load: () => ownResume() }} />
            <Button
              size="sm"
              variant="ghost"
              busy={busyWith === "remove"}
              disabled={busy}
              onClick={() => {
                if (window.confirm("Remove your resume? Nobody will be able to open it any more."))
                  void save(() => deleteResume(), { key: "remove", done: "Your resume is removed." });
              }}
            >
              <Trash2 aria-hidden className="size-3.5" />
              Remove
            </Button>
          </div>
          <div className="mt-3 border-t border-line pt-3.5">
            <ResumeOnCardSwitch onCard={resume.onCard} />
          </div>
        </div>
      )}
      <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
        <label className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-xl bg-ink px-4 text-sm font-medium text-paper transition-colors hover:bg-ink-3 has-[:disabled]:opacity-60 has-[:focus-visible]:ring-4 has-[:focus-visible]:ring-ink/20">
          {busyWith === "upload" ? <LoaderCircle aria-hidden className="size-3.5 animate-spin" /> : <Upload aria-hidden className="size-3.5" />}
          {busyWith === "upload" ? "Saving..." : resume ? "Upload a new one" : "Upload your resume"}
          <input
            type="file"
            accept={CV_ACCEPT}
            disabled={busy}
            className="sr-only"
            onChange={(e) => {
              upload(e.currentTarget.files?.[0]);
              // So picking the same file again still counts as a change.
              e.currentTarget.value = "";
            }}
          />
        </label>
        <span className="text-sm text-mute">
          PDF or DOCX, up to 5 MB.{!resume && " It also opens from your member card, for anyone who scans it. You can turn that off."}
        </span>
      </div>
      {error && (
        <div className="mt-3">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </Panel>
  );
}

/** Employer: the people who applied to one opening from the job board, with their contact details and CV. */
export function Applicants({ openingId }: { openingId: string }) {
  const { data, error } = useApplicants(openingId);
  if (!data) return error ? <FormMessage status="error" message={errorText(error)} /> : <Skeleton className="h-24" />;
  if (data.length === 0) return null;
  return (
    <section aria-label="Applications from the job board" className="mt-6 border-t border-line pt-5">
      <h3 className="flex items-center gap-2 font-medium text-fg">
        Applications from the job board <Chip>{data.length}</Chip>
      </h3>
      <p className="mt-1 mb-3 text-sm text-ink-soft">
        They applied to you directly, so contact them yourself. To take a turn in the line, they need to join Job Rotator.
      </p>
      <ul className="flex flex-col gap-2">
        {data.map((a) => (
          <li key={a.id} className="flex flex-wrap items-start gap-x-4 gap-y-3 rounded-xl border border-line px-4 py-3">
            <div className="min-w-0 flex-1">
              <p className="font-medium text-fg">{a.name}</p>
              <p className="mt-1 flex flex-wrap gap-x-4 gap-y-1 text-sm text-fg">
                <a href={`mailto:${a.email}`} className="inline-flex items-center gap-1.5 break-all underline-offset-4 hover:underline">
                  <Mail aria-hidden className="size-3.5 shrink-0" />
                  {a.email}
                </a>
                <a href={`tel:${a.phone.replace(/\s/g, "")}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                  <Phone aria-hidden className="size-3.5" />
                  {a.phone}
                </a>
              </p>
              {a.coverNote && <p className="mt-2 text-sm whitespace-pre-line text-ink-soft">{a.coverNote}</p>}
              <p className="mt-1.5 text-sm text-mute">Applied {shortDate(a.createdAt, true)}</p>
            </div>
            {a.builtCv ? (
              <BuiltCvButton whose={`${a.name}'s resume`} cv={a.builtCv} />
            ) : (
              a.hasCv && <FileButton file={{ title: `${a.name}'s resume`, load: () => applicantCv(openingId, a.id) }}>View resume</FileButton>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
