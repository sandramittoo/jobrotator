"use client";

import { CircleCheck, Info, LoaderCircle, Send } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { Checkbox, FileInput, Honeypot, Input, Textarea } from "@/components/ui/fields";
import { isSampleJob, type Job } from "@/data/jobs";
import { applySchema, CV_ACCEPT, validateCv } from "@/lib/schemas";
import { useFormSubmit } from "@/lib/useFormSubmit";

export function ApplyModal({ job, onClose }: { job: Job | null; onClose: () => void }) {
  return (
    <Modal
      open={Boolean(job)}
      onClose={onClose}
      title={job ? `Apply for ${job.title}` : "Apply"}
      description={job ? `${job.company} · ${job.location} · ${job.type}` : undefined}
    >
      {job && (isSampleJob(job.id) ? <SampleNote onDone={onClose} /> : <ApplyForm key={job.id} job={job} onDone={onClose} />)}
    </Modal>
  );
}

/** Sample listings show what the board looks like; there is no employer behind them to receive an application. */
function SampleNote({ onDone }: { onDone: () => void }) {
  return (
    <div role="status" className="flex flex-col items-center py-6 text-center">
      <span className="grid size-16 place-items-center rounded-full bg-surface text-fg">
        <Info aria-hidden className="size-8" />
      </span>
      <h3 className="mt-6 font-display text-2xl font-bold tracking-[-0.03em]">This is a sample listing</h3>
      <p className="mt-2 max-w-sm leading-relaxed text-ink-soft">
        It shows how jobs appear on Job Rotator, so there is no one to apply to yet. Real openings from employers are listed
        first on the board.
      </p>
      <Button onClick={onDone} className="mt-8" autoFocus>
        Back to jobs
      </Button>
    </div>
  );
}

function ApplyForm({ job, onDone }: { job: Job; onDone: () => void }) {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: applySchema,
    endpoint: "/v1/applications",
    multipart: true,
    resetOnSuccess: false,
    validateExtra: (data) => {
      const cv = data.get("cv");
      const error = validateCv(cv instanceof File ? cv : null);
      return error ? { cv: error } : {};
    },
  });
  const busy = status === "submitting";

  if (status === "success") {
    return (
      <div role="status" aria-live="polite" className="flex flex-col items-center py-6 text-center">
        <span className="grid size-16 animate-rise place-items-center rounded-full bg-surface text-fg">
          <CircleCheck aria-hidden className="size-8" />
        </span>
        <h3 className="mt-6 font-display text-2xl font-bold tracking-[-0.03em]">Application sent</h3>
        <p className="mt-2 max-w-sm leading-relaxed text-ink-soft">{message}</p>
        <Button onClick={onDone} className="mt-8" autoFocus>
          Back to jobs
        </Button>
      </div>
    );
  }

  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label={`Apply for ${job.title}`} className="relative grid gap-5 sm:grid-cols-2">
      <Honeypot />
      <input type="hidden" name="jobId" value={job.id} />
      <Input label="Full name" name="name" autoComplete="name" error={errors.name} fieldClassName="sm:col-span-2" />
      <Input label="Email" name="email" type="email" autoComplete="email" error={errors.email} />
      <Input label="Phone" name="phone" type="tel" autoComplete="tel" placeholder="416 555 0123" error={errors.phone} />
      <div className="sm:col-span-2">
        <FileInput label="Resume" name="cv" accept={CV_ACCEPT} error={errors.cv} />
      </div>
      <Textarea
        label="Cover note"
        name="coverNote"
        optional
        rows={4}
        placeholder="A few lines on why this role suits you"
        error={errors.coverNote}
        fieldClassName="sm:col-span-2"
      />
      <Checkbox
        name="consent"
        className="sm:col-span-2"
        error={errors.consent}
        label="I agree that Job Rotator may store my details and share them with this employer for this application."
      />
      <div className="flex flex-col gap-4 sm:col-span-2">
        <FormMessage status={status} message={message} />
        <Button type="submit" size="lg" disabled={busy} aria-busy={busy} className="w-full">
          {busy ? (
            <>
              <LoaderCircle aria-hidden className="size-4 animate-spin" />
              Sending application
            </>
          ) : (
            <>
              Submit application
              <Send aria-hidden className="size-4" />
            </>
          )}
        </Button>
      </div>
    </form>
  );
}
