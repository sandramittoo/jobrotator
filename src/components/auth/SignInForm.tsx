"use client";

import { ArrowRight, Briefcase, CircleAlert, LoaderCircle, ShieldCheck, UserRound } from "lucide-react";
import { SignIn } from "@clerk/nextjs";
import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { useEffect, useState, useSyncExternalStore, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { Input } from "@/components/ui/fields";
import { issues, signInSchema } from "@/lib/platform/schemas";
import { ADMIN_EMAIL, DEMO_PASSWORD } from "@/lib/platform/seed";
import { platform } from "@/lib/platform/store";
import { clerkEnabled } from "@/lib/authMode";
import { safeNext } from "@/lib/safeNext";
import { setupPath } from "@/lib/setupPath";
import { AccountError } from "./AccountError";
import { AuthHeading } from "./AuthLayout";
import { clerkFormTheme } from "./ClerkTheme";
import { PasswordInput } from "./PasswordInput";
import { ROLE_HOME, useAccount } from "./useAccount";

export { ROLE_HOME };

const SAMPLES = [
  { icon: UserRound, label: "Member", who: "Alex Morgan", email: "alex@example.com" },
  { icon: Briefcase, label: "Employer", who: "Lumen & Pine Hotels", email: "dana@example.com" },
  { icon: ShieldCheck, label: "Admin", who: "Job Rotator team", email: ADMIN_EMAIL },
];


function DemoSignInForm() {
  const router = useRouter();
  const params = useSearchParams();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState("");
  const [busy, setBusy] = useState(false);
  const [forgot, setForgot] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setFailure("");
    const parsed = signInSchema.safeParse({ email: email.trim(), password });
    if (!parsed.success) return setErrors(issues(parsed.error));
    setErrors({});
    setBusy(true);
    const result = await platform.signInWithPassword(parsed.data.email, parsed.data.password);
    if (!result.ok) {
      setBusy(false);
      setFailure(result.error);
      return;
    }
    router.push(safeNext(params.get("next")) ?? ROLE_HOME[result.role]);
  }

  return (
    <div>
      <AuthHeading eyebrow="Welcome back" title="Sign in">
        One sign in for members, employers and the Job Rotator team.
      </AuthHeading>

      <form noValidate onSubmit={submit} className="mt-8 flex flex-col gap-4">
        {failure && (
          <p role="alert" className="flex items-start gap-2 rounded-xl bg-[#fdecea] px-3.5 py-3 text-sm font-medium text-danger">
            <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
            {failure}
          </p>
        )}
        <Input label="Email" type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} error={errors.email} />
        <PasswordInput autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} error={errors.password} />
        <div className="-mt-1 flex justify-end">
          <button
            type="button"
            onClick={() => setForgot((v) => !v)}
            aria-expanded={forgot}
            className="text-sm font-medium text-ink underline-offset-4 hover:underline"
          >
            Forgot your password?
          </button>
        </div>
        {forgot && (
          <p className="animate-rise rounded-xl bg-surface px-4 py-3 text-sm text-ink-soft">
            Password reset emails arrive with the backend. For now, contact the Job Rotator team and we will
            help you get back in.
          </p>
        )}
        <Button type="submit" size="lg" className="mt-2 w-full" disabled={busy}>
          {busy ? <LoaderCircle aria-hidden className="size-4 animate-spin" /> : null}
          {busy ? "Signing in" : "Sign in"}
          {!busy && <ArrowRight aria-hidden className="size-4" />}
        </Button>
      </form>

      <p className="mt-6 text-center text-ink-soft">
        New to Job Rotator?{" "}
        <Link href="/signup" className="font-medium text-ink underline underline-offset-4">
          Create an account
        </Link>
      </p>

      <div className="mt-8 rounded-[0.875rem] border border-dashed border-line-strong p-4">
        <p className="text-sm font-medium text-fg">Trying the demo?</p>
        <p className="text-sm text-mute">Tap a sample account to fill it in. The password is {DEMO_PASSWORD}.</p>
        <ul className="mt-3 grid gap-2 sm:grid-cols-3">
          {SAMPLES.map((s) => (
            <li key={s.email}>
              <button
                type="button"
                onClick={() => {
                  setEmail(s.email);
                  setPassword(DEMO_PASSWORD);
                  setErrors({});
                  setFailure("");
                }}
                className="flex w-full items-center gap-2.5 rounded-xl bg-surface px-3 py-2.5 text-left transition-colors hover:bg-tint"
              >
                <s.icon aria-hidden className="size-4 shrink-0 text-ink" />
                <span className="min-w-0">
                  <span className="block text-sm font-medium text-fg">{s.label}</span>
                  <span className="block truncate text-xs text-mute">{s.who}</span>
                </span>
              </button>
            </li>
          ))}
        </ul>
      </div>
    </div>
  );
}

const watchHash = (changed: () => void) => {
  window.addEventListener("hashchange", changed);
  return () => window.removeEventListener("hashchange", changed);
};

/**
 * What Clerk's form is doing. An email it does not know turns the form from
 * sign in to sign up without a word ("unknown"), so the heading has to say so,
 * or a typo looks like a forgotten password. The steps after that, and someone
 * new coming back from Google with a detail missing, are "creating".
 */
function useFormStage(): "signin" | "unknown" | "creating" {
  return useSyncExternalStore(
    watchHash,
    () => {
      const step = window.location.hash.split("?")[0].replace(/\/$/, "");
      return step === "#/create" ? "unknown" : step.startsWith("#/create/") ? "creating" : "signin";
    },
    () => "signin",
  );
}

/**
 * Clerk's sign in under the same heading. Clerk brings the person back to
 * this page once they are in; it then sends them to their dashboard, or to
 * make a profile if they do not have one yet.
 *
 * Someone new who presses Google here is signed up, not signed in, and Clerk
 * redirects that separately (to the home page unless told otherwise). So both
 * redirects are set, and `withSignUp` keeps any missing detail Clerk still
 * needs, such as a name, on this page.
 */
function ClerkSignInForm() {
  const router = useRouter();
  const params = useSearchParams();
  const me = useAccount();
  const stage = useFormStage();
  const next = safeNext(params.get("next"));
  const back = next ? `/signin?next=${encodeURIComponent(next)}` : "/signin";

  useEffect(() => {
    // An API error is not "no profile": stay here and offer a retry instead of routing.
    if (!me.ready || !me.signedIn || me.error) return;
    router.replace(me.role ? (next ?? ROLE_HOME[me.role]) : setupPath(next));
  }, [me.ready, me.signedIn, me.role, me.error, next, router]);

  return (
    <div>
      {stage === "signin" ? (
        <AuthHeading eyebrow="Welcome back" title="Sign in">
          One sign in for members, employers and the Job Rotator team.
        </AuthHeading>
      ) : (
        <AuthHeading eyebrow={stage === "unknown" ? "No account with that email" : "Nearly there"} title="Create your account">
          {stage === "unknown"
            ? "We could not find an account for the email you entered. Check it for a typo, or choose a password to join with it."
            : "Finish this step, then you can set up your profile."}
        </AuthHeading>
      )}
      <div className="mt-8">
        {me.signedIn && me.error ? (
          <AccountError message={me.error} onRetry={me.retry} />
        ) : me.signedIn ? (
          <p role="status" className="flex items-center gap-2 text-ink-soft">
            <LoaderCircle aria-hidden className="size-4 animate-spin" />
            Signing in
          </p>
        ) : (
          <SignIn
            routing="hash"
            withSignUp
            forceRedirectUrl={back}
            signUpForceRedirectUrl={back}
            signUpUrl="/signup"
            appearance={clerkFormTheme}
          />
        )}
      </div>
      <p className="mt-6 text-center text-ink-soft">
        {stage === "signin" ? "New to Job Rotator?" : "Already have an account?"}{" "}
        {stage === "signin" ? (
          <Link href="/signup" className="font-medium text-ink underline underline-offset-4">
            Create an account
          </Link>
        ) : (
          // Clerk's own steps live in the hash, so this has to be a plain link for it to notice.
          <a href="#/" className="font-medium text-ink underline underline-offset-4">
            Back to sign in
          </a>
        )}
      </p>
    </div>
  );
}

export const SignInForm = clerkEnabled ? ClerkSignInForm : DemoSignInForm;
