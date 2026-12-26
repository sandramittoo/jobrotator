"use client";

import { useAuth } from "@clerk/nextjs";
import { ArrowRight, CircleAlert, LoaderCircle } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { Input, Select } from "@/components/ui/fields";
import { LOCATIONS, type Location } from "@/data/jobs";
import { createEmployer } from "@/lib/authApi";
import { clerkEnabled } from "@/lib/authMode";
import { employerSchema, issues, passwordSchema } from "@/lib/platform/schemas";
import { platform } from "@/lib/platform/store";
import { AccountError } from "./AccountError";
import { AuthHeading } from "./AuthLayout";
import { ClerkSignUpStep } from "./ClerkSignUpStep";
import { PasswordInput } from "./PasswordInput";
import { ROLE_HOME, useAccount } from "./useAccount";

type Draft = { name: string; contact: string; email: string; location: Location | ""; password: string };
type Valid = { name: string; contact: string; email: string; location: Location };
/** What a submit returns: field errors and a message for the top of the form, if any. */
type Outcome = { errors?: Record<string, string>; failure?: string } | void;

function Heading() {
  return (
    <AuthHeading eyebrow="For corporations" title="Register your company">
      Free to register. Post your first opening straight after.
    </AuthHeading>
  );
}

function Footer() {
  return (
    <>
      <p className="mt-4 text-center text-xs text-mute">
        By creating an account you agree to our{" "}
        <Link href="/terms" className="underline underline-offset-2 hover:text-ink">Terms</Link> and{" "}
        <Link href="/privacy" className="underline underline-offset-2 hover:text-ink">Privacy Policy</Link>.
      </p>
      <p className="mt-6 text-center text-ink-soft">
        Already registered?{" "}
        <Link href="/signin?next=/hire" className="font-medium text-ink underline underline-offset-4">
          Sign in
        </Link>
      </p>
    </>
  );
}

/**
 * The company details form. With `withPassword` it also asks for a password
 * (demo mode); with Clerk the email comes from the sign in and is locked.
 */
function EmployerForm({
  initial,
  lockEmail = false,
  withPassword,
  check,
  onSubmit,
}: {
  initial: Partial<Draft>;
  lockEmail?: boolean;
  withPassword: boolean;
  /** Extra checks on valid details, shown with the other field errors. */
  check?: (data: Valid) => Record<string, string>;
  onSubmit: (data: Valid, password: string) => Promise<Outcome>;
}) {
  const [d, setD] = useState<Draft>({ name: "", contact: "", email: "", location: "", password: "", ...initial });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setFailure("");
    const parsed = employerSchema.safeParse({ ...d, email: d.email.trim(), location: d.location || undefined });
    const found = parsed.success ? {} : issues(parsed.error);
    if (withPassword) {
      const pw = passwordSchema.safeParse(d.password);
      if (!pw.success) found.password = pw.error.issues[0].message;
    }
    if (parsed.success && check) Object.assign(found, check(parsed.data));
    setErrors(found);
    if (!parsed.success || Object.keys(found).length) return;
    setBusy(true);
    // Anything unexpected must hand the form back, not leave the button spinning.
    const outcome = await onSubmit(parsed.data, d.password).catch(() => ({ errors: undefined, failure: "Something went wrong. Please try again." }));
    if (outcome) {
      setBusy(false);
      setErrors(outcome.errors ?? {});
      setFailure(outcome.failure ?? "");
    }
  }

  return (
    <form noValidate onSubmit={submit} className="mt-8 grid gap-4">
      {failure && (
        <p role="alert" className="flex items-start gap-2 rounded-xl bg-[#fdecea] px-3.5 py-3 text-sm font-medium text-danger">
          <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
          {failure}
        </p>
      )}
      <Input label="Company name" autoComplete="organization" value={d.name} onChange={(e) => setD({ ...d, name: e.target.value })} error={errors.name} />
      <Input label="Your name" autoComplete="name" value={d.contact} onChange={(e) => setD({ ...d, contact: e.target.value })} error={errors.contact} />
      <Input
        label="Work email"
        type="email"
        autoComplete="email"
        value={d.email}
        readOnly={lockEmail}
        hint={lockEmail ? "The email you signed up with." : undefined}
        onChange={(e) => setD({ ...d, email: e.target.value })}
        error={errors.email}
      />
      <Select
        label="Main location"
        value={d.location}
        onChange={(e) => setD({ ...d, location: e.target.value as Location })}
        error={errors.location}
        options={[{ value: "", label: "Choose a location" }, ...LOCATIONS.map((l) => ({ value: l, label: l }))]}
      />
      {withPassword && (
        <PasswordInput
          label="Create a password"
          autoComplete="new-password"
          hint="At least 8 characters, with a letter and a number."
          value={d.password}
          onChange={(e) => setD({ ...d, password: e.target.value })}
          error={errors.password}
        />
      )}
      <Button type="submit" size="lg" className="mt-2 w-full" disabled={busy}>
        {busy ? <LoaderCircle aria-hidden className="size-4 animate-spin" /> : null}
        {busy ? "Creating your account" : "Register and start hiring"}
        {!busy && <ArrowRight aria-hidden className="size-4" />}
      </Button>
    </form>
  );
}

/** Demo mode: the in-browser store, exactly as before. */
function DemoEmployerSignUpForm() {
  const router = useRouter();
  return (
    <div>
      <Heading />
      <EmployerForm
        initial={{}}
        withPassword
        check={(data): Record<string, string> =>
          platform.emailTaken(data.email) ? { email: "An account already uses this email. Sign in instead." } : {}
        }
        onSubmit={async (data, password) => {
          await platform.registerEmployer(data, password);
          router.push("/hire?welcome=1");
        }}
      />
      <Footer />
    </div>
  );
}

/**
 * Clerk: first the sign up (email and password, or whatever the Clerk
 * dashboard allows), then the company details, sent to POST /v1/employers.
 */
function ClerkEmployerSignUpForm() {
  const router = useRouter();
  const me = useAccount();
  const { getToken } = useAuth();
  // Set once this form has created the profile, so its own redirect wins.
  const finishing = useRef(false);

  // Someone who already has a profile has nothing to register.
  useEffect(() => {
    if (finishing.current) return;
    if (me.ready && me.role) router.replace(ROLE_HOME[me.role]);
  }, [me.ready, me.role, router]);

  return (
    <div>
      <Heading />
      {me.signedIn && me.error ? (
        <div className="mt-8">
          <AccountError message={me.error} onRetry={me.retry} />
        </div>
      ) : !me.signedIn && me.ready ? (
        <div className="mt-8">
          <ClerkSignUpStep returnTo="/register" />
        </div>
      ) : !me.ready || me.role ? (
        <div className="mt-8 h-[26rem] skeleton rounded-[1rem]" />
      ) : (
        <EmployerForm
          initial={{ contact: me.name, email: me.email }}
          lockEmail
          withPassword={false}
          onSubmit={async (data) => {
            const res = await createEmployer(() => getToken(), data);
            if (!res.ok) return { errors: res.errors, failure: res.message };
            // Pick up the new role now, so the header and redirects stop treating them as new.
            finishing.current = true;
            await me.refresh();
            router.push("/hire?welcome=1");
          }}
        />
      )}
      <Footer />
    </div>
  );
}

export const EmployerSignUpForm = clerkEnabled ? ClerkEmployerSignUpForm : DemoEmployerSignUpForm;
