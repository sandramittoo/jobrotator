"use client";

import { ArrowUpRight, LoaderCircle } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Honeypot, Input, Select, Textarea } from "@/components/ui/fields";
import { STARTUP_NEEDS, STARTUP_STAGES, startupSchema } from "@/lib/schemas";
import { useFormSubmit } from "@/lib/useFormSubmit";

export function StartupForm() {
  const { onSubmit, onChange, errors, status, message } = useFormSubmit({
    schema: startupSchema,
    endpoint: "/v1/forms/startup",
  });
  const busy = status === "submitting";

  return (
    <form noValidate onSubmit={onSubmit} onChange={onChange} aria-label="Startup help request" className="grid gap-5 sm:grid-cols-2">
      <Honeypot />
      <Input label="Your name" name="name" autoComplete="name" error={errors.name} />
      <Input label="Email" name="email" type="email" autoComplete="email" error={errors.email} />
      <Input
        label="Business name"
        name="business"
        optional
        autoComplete="organization"
        error={errors.business}
        fieldClassName="sm:col-span-2"
      />
      <Select
        label="Where are you now?"
        name="stage"
        defaultValue={STARTUP_STAGES[0]}
        error={errors.stage}
        fieldClassName="sm:col-span-2"
        options={STARTUP_STAGES.map((v) => ({ value: v, label: v }))}
      />
      <Select
        label="What do you need help with?"
        name="need"
        defaultValue={STARTUP_NEEDS[0]}
        error={errors.need}
        fieldClassName="sm:col-span-2"
        options={STARTUP_NEEDS.map((v) => ({ value: v, label: v }))}
      />
      <Textarea
        label="Tell us about your business"
        name="message"
        optional
        placeholder="What you want to build, and where you are stuck."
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
              Ask for startup help
              <ArrowUpRight aria-hidden className="size-4" />
            </>
          )}
        </Button>
      </div>
    </form>
  );
}
