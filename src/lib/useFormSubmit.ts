"use client";

import { useState, type FormEvent } from "react";
import type { z } from "zod";
import { ApiFailure, apiFetch } from "./apiClient";
import { toFieldErrors, type FieldErrors } from "./schemas";

export type FormStatus = "idle" | "submitting" | "success" | "error";

type Options = {
  schema: z.ZodType;
  /** The API path, such as /v1/forms/contact. Every form is public, so no sign-in token is sent. */
  endpoint: string;
  /** Send multipart FormData (for file uploads) instead of JSON. */
  multipart?: boolean;
  /** Extra checks that the schema cannot express, such as files. */
  validateExtra?: (data: FormData) => FieldErrors;
  /** Reset the form fields after a successful submit. Defaults to true. */
  resetOnSuccess?: boolean;
};

export function useFormSubmit({
  schema,
  endpoint,
  multipart,
  validateExtra,
  resetOnSuccess = true,
}: Options) {
  const [errors, setErrors] = useState<FieldErrors>({});
  const [status, setStatus] = useState<FormStatus>("idle");
  const [message, setMessage] = useState("");

  function fail(form: HTMLFormElement, next: FieldErrors, text: string) {
    setErrors(next);
    setStatus("error");
    setMessage(text);
    const first = Object.keys(next)[0];
    form.querySelector<HTMLElement>(`[name="${first}"]`)?.focus();
  }

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (status === "submitting") return;
    const form = event.currentTarget;
    const data = new FormData(form);
    const values: Record<string, string> = {};
    for (const [key, value] of data.entries()) {
      if (typeof value === "string") values[key] = value;
    }

    const parsed = schema.safeParse(values);
    const next: FieldErrors = parsed.success ? {} : toFieldErrors(parsed.error);
    Object.assign(next, validateExtra?.(data));
    if (Object.keys(next).length > 0) {
      fail(form, next, "Please check the highlighted fields.");
      return;
    }

    setErrors({});
    setStatus("submitting");
    setMessage("");
    try {
      const result = await apiFetch<{ message?: string }>(endpoint, {
        method: "POST",
        auth: false,
        ...(multipart ? { form: data } : { json: values }),
      });
      setStatus("success");
      setMessage(result.message ?? "Sent.");
      if (resetOnSuccess) form.reset();
    } catch (error) {
      if (error instanceof ApiFailure) {
        fail(form, error.errors ?? {}, error.message);
        return;
      }
      setStatus("error");
      setMessage("Something went wrong on our side. Please try again.");
    }
  }

  /** Clear a field's error as soon as the person edits it. */
  function onChange(event: FormEvent<HTMLFormElement>) {
    const target = event.target as HTMLInputElement;
    if (target.name && errors[target.name]) {
      setErrors((prev) => ({ ...prev, [target.name]: undefined }));
    }
  }

  function reset() {
    setErrors({});
    setStatus("idle");
    setMessage("");
  }

  return { onSubmit, onChange, errors, status, message, reset };
}
