"use client";

import { Pencil } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useSignInSettings } from "@/components/auth/SignInSettings";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { Input, Select } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { LOCATIONS, type Location } from "@/data/jobs";
import { ApiFailure } from "@/lib/apiClient";
import type { Employer } from "@/lib/platform/types";
import { useSave } from "@/lib/useSave";

export type CompanyChanges = Pick<Employer, "name" | "contact" | "location">;

/** The company's own details, as people see them on its openings and emails. */
export function CompanyDetails({ employer, onSave }: { employer: Employer; onSave: (changes: CompanyChanges) => void | Promise<unknown> }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button size="sm" variant="outline-light" aria-haspopup="dialog" onClick={() => setOpen(true)}>
        <Pencil aria-hidden className="size-4" />
        Company details
      </Button>
      <Modal open={open} onClose={() => setOpen(false)} title="Company details" description="Members see these on your openings and offers.">
        <DetailsForm employer={employer} onSave={onSave} onDone={() => setOpen(false)} />
      </Modal>
    </>
  );
}

function DetailsForm({ employer, onSave, onDone }: { employer: Employer; onSave: (changes: CompanyChanges) => void | Promise<unknown>; onDone: () => void }) {
  const [d, setD] = useState<CompanyChanges>({ name: employer.name, contact: employer.contact, location: employer.location });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const { save, busy, error, setError } = useSave();
  const openSignIn = useSignInSettings();

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    const clean = { ...d, name: d.name.trim(), contact: d.contact.trim() };
    const missing: Record<string, string> = {};
    // Same rules and words as EmployerPatchValidator in the API.
    if (clean.name.length < 2 || clean.name.length > 120) missing.name = "Enter your business name, between 2 and 120 characters.";
    if (clean.contact.length < 2 || clean.contact.length > 80) missing.contact = "Enter a contact name, between 2 and 80 characters.";
    setErrors(missing);
    setError("");
    if (Object.keys(missing).length) return;
    const saved = await save(
      async () => {
        try {
          await onSave(clean);
        } catch (err) {
          if (err instanceof ApiFailure && err.errors) setErrors(err.errors);
          throw err;
        }
      },
      { done: "Your company details are saved." },
    );
    if (saved) onDone();
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-5">
      <Input label="Company name" value={d.name} maxLength={120} autoComplete="organization" onChange={(e) => setD({ ...d, name: e.target.value })} error={errors.name} />
      <Input label="Contact person" value={d.contact} maxLength={80} autoComplete="name" onChange={(e) => setD({ ...d, contact: e.target.value })} error={errors.contact} hint="Who people ask for when they say yes." />
      <Select
        label="Location"
        value={d.location}
        onChange={(e) => setD({ ...d, location: e.target.value as Location })}
        error={errors.location}
        options={LOCATIONS.map((l) => ({ value: l, label: l }))}
      />
      <p className="text-sm text-ink-soft">
        We write to <span className="font-medium text-fg">{employer.email}</span>, and people who say yes to your work are given it. It is the address you sign in with.{" "}
        <button
          type="button"
          onClick={() => {
            // Its window cannot show over this one.
            onDone();
            openSignIn();
          }}
          className="font-medium text-ink underline underline-offset-4"
        >
          Change sign-in details
        </button>
      </p>
      {error && <FormMessage status="error" message={error} />}
      <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
        <Button variant="outline" onClick={onDone} disabled={busy}>
          Cancel
        </Button>
        <Button type="submit" busy={busy}>
          {busy ? "Saving..." : "Save details"}
        </Button>
      </div>
    </form>
  );
}
