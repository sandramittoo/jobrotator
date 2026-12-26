"use client";

import { useState } from "react";
import { toast, toastError } from "@/lib/toast";

export function errorText(e: unknown) {
  return e instanceof Error && e.message ? e.message : "Something went wrong. Please try again.";
}

type SaveOptions<T> = {
  /** Said in a toast once it has worked. */
  done?: string | ((result: T) => string);
  /** Which button is working, when there is more than one. */
  key?: string;
  /** Also say what went wrong in a toast: for when the message on the page could be out of sight. */
  loud?: boolean;
};

/**
 * A save behind a button: busy while it runs, the reason on the page when it
 * is refused, and a toast when it has worked. `save` resolves to whether it did.
 */
export function useSave() {
  const [busyWith, setBusyWith] = useState<string | null>(null);
  const [error, setError] = useState("");

  async function save<T>(action: () => T | Promise<T>, { done, key = "save", loud }: SaveOptions<T> = {}) {
    setBusyWith(key);
    setError("");
    try {
      const result = await action();
      const text = typeof done === "function" ? done(result) : done;
      if (text) toast(text);
      return true;
    } catch (e) {
      setError(errorText(e));
      if (loud) toastError(errorText(e));
      return false;
    } finally {
      setBusyWith(null);
    }
  }

  return { save, busy: busyWith !== null, busyWith, error, setError };
}
