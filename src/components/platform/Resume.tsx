"use client";

import { FileText, LoaderCircle, Mail, Phone, Trash2, Upload } from "lucide-react";
import { useState, useSyncExternalStore, type ReactNode } from "react";
import { CvPage } from "@/components/tools/CvPage";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { cvSnapshot, emptyCv, readCv, subscribeCv, type CvData } from "@/lib/cv";
import { shortDate } from "@/lib/platform/format";
import { applicantCv, deleteResume, ownResume, saveResume, useApplicants, type OpenResume } from "@/lib/platform/remote";
import type { ResumeMeta } from "@/lib/platform/types";
import { CV_ACCEPT, validateCv } from "@/lib/schemas";
import { Chip, Panel, PanelTitle } from "./ui";

/** "file" opens in a new tab; "built" was made in the CV builder, so it is drawn here. */
export type ResumeKind = "file" | "built";

function errorText(e: unknown) {
  return e instanceof Error && e.message ? e.message : "Something went wrong. Please try again.";
}

/** Opens someone's resume: a new tab for a file, a window on this page for one made in the CV builder. */
export function ResumeButton({
  kind,
  whose,
  load,
  children = "View resume",
}: {
  kind: ResumeKind;
  /** "Ana's resume", the window's title and what screen readers hear. */
  whose: string;
  load: () => Promise<OpenResume>;
  children?: ReactNode;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [built, setBuilt] = useState<CvData | null>(null);

  async function open() {
    // Opened before the request, or the browser blocks it as a pop-up.
    const tab = kind === "file" ? window.open("", "_blank") : null;
    setBusy(true);
    setError("");
    try {
      const { url, builtCv } = await load();
      if (builtCv) {
        tab?.close();
        setBuilt({ ...emptyCv, ...builtCv });
      } else if (url && tab) {
        tab.opener = null;
        tab.location.href = url;
      } else if (url) window.location.href = url;
    } catch (e) {
      tab?.close();
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <Button size="sm" variant="outline" disabled={busy} aria-label={`${typeof children === "string" ? children : "View"}: ${whose}`} onClick={open}>
        {busy ? <LoaderCircle aria-hidden className="size-3.5 animate-spin" /> : <FileText aria-hidden className="size-3.5" />}
        {children}
      </Button>
      {error && (
        <div className="w-full">
          <FormMessage status="error" message={error} />
        </div>
      )}
      <Modal open={built !== null} onClose={() => setBuilt(null)} title={whose} description="Made with the CV builder">
        {built && (
          <div className="@container overflow-hidden rounded-xl border border-line">
            <CvPage cv={built} />
          </div>
        )}
      </Modal>
    </>
  );
}

/** The member's own resume on their profile: add one, look at it, replace it or remove it. */
export function ResumePanel({ resume }: { resume: ResumeMeta | null }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState("");
  // A CV made in the builder on this device can be used instead of a file.
  const builtRaw = useSyncExternalStore(subscribeCv, cvSnapshot, () => "");
  const canUseBuilt = Boolean(builtRaw && readCv()?.name);

  async function run(action: () => Promise<unknown>, message: string) {
    setBusy(true);
    setError("");
    setSaved("");
    try {
      await action();
      setSaved(message);
    } catch (e) {
      setError(errorText(e));
    } finally {
      setBusy(false);
    }
  }

  function upload(file: File | undefined) {
    if (!file) return;
    const problem = validateCv(file);
    if (problem) {
      setSaved("");
      setError(problem);
      return;
    }
    void run(() => saveResume({ file }), "Your resume is saved.");
  }

  return (
    <Panel>
      <PanelTitle id="resume-title">Your resume</PanelTitle>
      <p className="-mt-2 mb-5 max-w-2xl text-ink-soft">
        A company can open it when you are in line for its rotation group, when you apply to its role, or when it offers you work.
        It sees everything in the file, including any phone number or address you put there.
      </p>
      {resume && (
        <div className="mb-4 flex flex-wrap items-center gap-3 rounded-xl border border-line bg-tint px-4 py-3">
          <FileText aria-hidden className="size-5 shrink-0" />
          <span className="min-w-0 flex-1 text-sm">
            <span className="block truncate font-medium text-fg">{resume.name}</span>
            <span className="block text-mute">Added {shortDate(resume.uploadedAt, true)}</span>
          </span>
          <ResumeButton kind={resume.built ? "built" : "file"} whose="Your resume" load={() => ownResume()}>
            View
          </ResumeButton>
          <Button
            size="sm"
            variant="ghost"
            disabled={busy}
            onClick={() => {
              if (window.confirm("Remove your resume? Companies will no longer be able to open it.")) void run(() => deleteResume(), "Your resume is removed.");
            }}
          >
            <Trash2 aria-hidden className="size-3.5" />
            Remove
          </Button>
        </div>
      )}
      <div className="flex flex-wrap items-center gap-2">
        <label className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-xl bg-ink px-4 text-sm font-medium text-paper transition-colors hover:bg-ink-3 has-[:disabled]:opacity-60 has-[:focus-visible]:ring-4 has-[:focus-visible]:ring-ink/20">
          {busy ? <LoaderCircle aria-hidden className="size-3.5 animate-spin" /> : <Upload aria-hidden className="size-3.5" />}
          {busy ? "Saving..." : resume ? "Upload a new one" : "Upload your resume"}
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
        {canUseBuilt && (
          <Button
            size="sm"
            variant="outline"
            disabled={busy}
            onClick={() => void run(() => saveResume({ builtCv: JSON.stringify(readCv()) }), "Your CV from the builder is now your resume.")}
          >
            Use my built CV
          </Button>
        )}
        <span className="text-sm text-mute">PDF or DOCX, up to 5 MB</span>
      </div>
      {(error || saved) && (
        <div className="mt-3">
          <FormMessage status={error ? "error" : "success"} message={error || saved} />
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
              <ResumeButton kind="built" whose={`${a.name}'s resume`} load={async () => ({ url: null, builtCv: a.builtCv })} />
            ) : (
              a.hasCv && <ResumeButton kind="file" whose={`${a.name}'s resume`} load={() => applicantCv(openingId, a.id)} />
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}
