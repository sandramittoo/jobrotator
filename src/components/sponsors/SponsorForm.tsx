"use client";

import { ArrowUpRight, LoaderCircle } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Honeypot, Input, Select, Textarea } from "@/components/ui/fields";
import { SPONSOR_BUDGETS, SPONSOR_INTERESTS, sponsorSchema } from "@/lib/schemas";
import { useFormSubmit } from "@/lib/useFormSubmit";

export function SponsorForm() {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: sponsorSchema,
    endpoint: "/v1/forms/sponsor",
  });
  const busy = status === "submitting";

  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label="Sponsorship enquiry" className="grid gap-5 sm:grid-cols-2">
      <Honeypot />
      <Input label="Company" name="company" autoComplete="organization" error={errors.company} />
      <Input label="Your name" name="contactName" autoComplete="name" error={errors.contactName} />
      <Input label="Work email" name="email" type="email" autoComplete="email" error={errors.email} fieldClassName="sm:col-span-2" />
      <Select
        label="Interested in"
        name="interest"
        defaultValue={SPONSOR_INTERESTS[0]}
        error={errors.interest}
        options={SPONSOR_INTERESTS.map((v) => ({ value: v, label: v }))}
      />
      <Select
        label="Budget"
        optional
        name="budget"
        defaultValue={SPONSOR_BUDGETS[0]}
        options={SPONSOR_BUDGETS.map((v) => ({ value: v, label: v }))}
      />
      <Textarea
        label="Tell us about your goals"
        name="message"
        optional
        placeholder="Who you want to reach, and whether your own staff might join the rotation."
        error={errors.message}
        fieldClassName="sm:col-span-2"
      />
      <div className="flex flex-col gap-4 sm:col-span-2">
        <FormMessage status={status} message={message} />
        <Button type="submit" size="lg" disabled={busy} aria-busy={busy} className="w-full sm:w-auto sm:self-start">
          {busy ? (
            <>
              <LoaderCircle aria-hidden className="size-4 animate-spin" />
              Sending
            </>
          ) : (
            <>
              Start the conversation
              <ArrowUpRight aria-hidden className="size-4" />
            </>
          )}
        </Button>
      </div>
    </form>
  );
}
