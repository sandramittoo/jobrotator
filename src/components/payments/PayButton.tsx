"use client";

import { CreditCard, FlaskConical, LoaderCircle, Lock } from "lucide-react";
import { useEffect, useState, type ComponentProps, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";

/**
 * Leaves for Stripe's payment page. `start` asks the API for the page's
 * address and goes there. It stays busy while the browser leaves, and is
 * ready again if someone presses Back, when browsers show the page as it was.
 */
export function useCheckout() {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    const back = (e: PageTransitionEvent) => e.persisted && setBusy(false);
    window.addEventListener("pageshow", back);
    return () => window.removeEventListener("pageshow", back);
  }, []);

  async function start(checkout: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try {
      await checkout();
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : "We could not open the payment page. Please try again.");
      setBusy(false);
    }
  }

  return { busy, error, start };
}

/** A button that opens Stripe's payment page, with any problem shown under it. */
export function PayButton({
  checkout,
  children,
  variant,
  size,
  className,
}: {
  checkout: () => Promise<unknown>;
  children: ReactNode;
  variant?: "primary" | "outline" | "light";
  size?: ComponentProps<typeof Button>["size"];
  className?: string;
}) {
  const { busy, error, start } = useCheckout();
  return (
    <>
      <Button variant={variant} size={size} className={className} disabled={busy} aria-busy={busy} onClick={() => start(checkout)}>
        {busy ? <LoaderCircle aria-hidden className="size-4 animate-spin" /> : <CreditCard aria-hidden className="size-4" />}
        {busy ? "Opening the payment page" : children}
      </Button>
      {error && (
        <div className="basis-full">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </>
  );
}

/** Which card to use while payments are only a test. Shown only when the API says they are. */
export function TestModeNote() {
  return (
    <div className="flex gap-3 rounded-xl bg-surface p-4 text-sm leading-relaxed text-ink-soft">
      <FlaskConical aria-hidden className="mt-0.5 size-4 shrink-0 text-fg" />
      <p>
        <strong className="font-medium text-fg">Test mode.</strong> No real money is charged. Pay with card{" "}
        <span className="font-mono whitespace-nowrap text-fg">4242 4242 4242 4242</span>, any future date and any CVC.
      </p>
    </div>
  );
}

export function StripeNote() {
  return (
    <p className="flex items-center gap-1.5 text-xs text-mute">
      <Lock aria-hidden className="size-3 shrink-0" />
      Card details are handled by Stripe, never by this site.
    </p>
  );
}
