"use client";

import { ArrowUpRight, LoaderCircle } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Honeypot, Input, Textarea } from "@/components/ui/fields";
import { talentRequestSchema } from "@/lib/schemas";
import { useFormSubmit } from "@/lib/useFormSubmit";

export function TalentRequestForm() {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: talentRequestSchema,
    endpoint: "/v1/forms/talent",
  });
  const busy = status === "submitting";

  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label="Request talent" className="relative grid gap-5 sm:grid-cols-2">
      <Honeypot />
      <Input label="Company" name="company" autoComplete="organization" error={errors.company} />
      <Input label="Contact name" name="contactName" autoComplete="name" error={errors.contactName} />
      <Input
        label="Work email"
        name="email"
        type="email"
        autoComplete="email"
        error={errors.email}
        fieldClassName="sm:col-span-2"
      />
      <Input label="Role needed" name="role" placeholder="e.g. Line cook" error={errors.role} />
      <Input
        label="Headcount"
        name="headcount"
        type="number"
        inputMode="numeric"
        min={1}
        max={500}
        defaultValue={1}
        error={errors.headcount}
      />
      <Textarea
        label="Anything else we should know?"
        name="message"
        optional
        placeholder="Start date, schedule, must-have skills"
        error={errors.message}
        fieldClassName="sm:col-span-2"
      />
      <div className="flex flex-col gap-4 sm:col-span-2">
        <FormMessage status={status} message={message} />
        <Button type="submit" size="lg" disabled={busy} aria-busy={busy} className="w-full sm:w-auto sm:self-start">
          {busy ? (
            <>
              <LoaderCircle aria-hidden className="size-4 animate-spin" />
              Sending request
            </>
          ) : (
            <>
              Request talent
              <ArrowUpRight aria-hidden className="size-4" />
            </>
          )}
        </Button>
      </div>
    </form>
  );
}
