"use client";

import { useAuth } from "@clerk/nextjs";
import { ArrowLeft, ArrowRight, Check, CircleAlert } from "lucide-react";
import Link from "next/link";
import { AccountError } from "@/components/auth/AccountError";
import { ClerkSignUpStep } from "@/components/auth/ClerkSignUpStep";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { ROLE_HOME, useAccount } from "@/components/auth/useAccount";
import { useRouter } from "next/navigation";
import { useEffect, useRef, useState, type FormEvent } from "react";
import type { z } from "zod";
import { Button } from "@/components/ui/Button";
import { addCredential, createMember, type NewMemberBody } from "@/lib/authApi";
import { clerkEnabled } from "@/lib/authMode";
import { cn } from "@/lib/format";
import {
  issues,
  memberAvailabilitySchema,
  memberBasicsSchema,
  memberCredentialsSchema,
  memberPlanSchema,
  memberSkillsSchema,
  passwordSchema,
} from "@/lib/platform/schemas";
import { getMembership } from "@/lib/platform/membership";
import { useCheckoutConfig } from "@/lib/platform/remote";
import { platform } from "@/lib/platform/store";
import {
  AvailabilitySection,
  BasicsSection,
  CredentialsSection,
  draftToInput,
  emptyDraft,
  PlanSection,
  SkillsSection,
  type MemberDraft,
} from "./MemberFields";

const STEPS: { title: string; short: string; intro: string; schema: z.ZodObject }[] = [
  { title: "About you", short: "About you", intro: "The basics, so employers can reach you once you say yes.", schema: memberBasicsSchema },
  {
    title: "Your skills", short: "Skills",
    intro: "Most agencies ask for one. We ask for up to three, so more doors can open for you.",
    schema: memberSkillsSchema,
  },
  {
    title: "Education and certificates", short: "Education",
    intro: "Degrees, diplomas and certificates such as Food Handler or Working at Heights. Some roles need them.",
    schema: memberCredentialsSchema,
  },
  { title: "When you can work", short: "Availability", intro: "Tell us what fits your life right now. You can change it any time.", schema: memberAvailabilitySchema },
  { title: "Your membership", short: "Membership", intro: "Priced by stage of life. Every plan gets the same place in line.", schema: memberPlanSchema },
];

/** The step that asks for a field, so an error from the API can be shown where it belongs. */
function stepOf(field: string) {
  const top = field.split(/[.[]/)[0];
  const i = STEPS.findIndex((s) => top in s.schema.shape);
  return i < 0 ? 0 : i;
}

/** The phone pattern the API checks, so the mistake shows on the first step and not at the end. */
const PHONE = /^\+?[\d\s().-]{7,20}$/;

/** What finishing returns when it did not work: field errors and a message for the top of the form. */
type Outcome = { errors?: Record<string, string>; failure?: string } | void;

type WizardProps = {
  /** Demo mode asks for a password on the first step; with Clerk the sign up already did. */
  withPassword: boolean;
  /** With Clerk the email is the one the person signed up with. */
  lockEmail?: boolean;
  phoneRequired?: boolean;
  /** Card payments are on, so paying for the membership comes right after the profile. */
  payNext?: boolean;
  initial?: Partial<MemberDraft>;
  /** Keeps a half-filled profile in this tab under this name, so a refresh or a wrong turn does not lose it. */
  keepAs?: string;
  /** Checks on the first step beyond its schema. */
  checkBasics: (draft: MemberDraft, password: string) => Record<string, string>;
  finish: (draft: MemberDraft, password: string) => Promise<Outcome>;
};

/** What was kept in this tab, or nothing. Storage can be off or hold something old, and neither may stop anyone joining. */
function readKept(key: string | undefined): { step: number; draft: Partial<MemberDraft> } | null {
  if (!key) return null;
  try {
    const kept = JSON.parse(sessionStorage.getItem(key) ?? "null") as { step?: unknown; draft?: Partial<MemberDraft> } | null;
    if (!kept?.draft || !Array.isArray(kept.draft.skills) || !Array.isArray(kept.draft.credentials)) return null;
    const step = Number(kept.step);
    return { step: Number.isInteger(step) && step >= 0 && step < STEPS.length ? step : 0, draft: kept.draft };
  } catch {
    return null;
  }
}

function Wizard({ withPassword, lockEmail = false, phoneRequired = false, payNext = false, initial, keepAs, checkBasics, finish }: WizardProps) {
  const [kept] = useState(() => readKept(keepAs));
  const [step, setStep] = useState(kept?.step ?? 0);
  const [draft, setDraft] = useState<MemberDraft>(() => ({
    ...emptyDraft(),
    ...initial,
    ...kept?.draft,
    // The email always comes from the sign in, whatever was kept.
    ...(lockEmail ? { email: initial?.email ?? "" } : {}),
  }));
  useEffect(() => {
    if (!keepAs) return;
    try {
      sessionStorage.setItem(keepAs, JSON.stringify({ step, draft }));
    } catch {
      // Private mode or a full store: joining still works, it just is not kept.
    }
  }, [keepAs, step, draft]);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [failure, setFailure] = useState("");
  const headingRef = useRef<HTMLHeadingElement>(null);
  const failureRef = useRef<HTMLParagraphElement>(null);
  // The button is at the bottom of a long form and the reason is at the top, so bring it into view.
  useEffect(() => {
    if (failure) failureRef.current?.scrollIntoView({ block: "center", behavior: "smooth" });
  }, [failure]);
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);

  const current = STEPS[step];
  const last = step === STEPS.length - 1;
  const finishLabel = withPassword
    ? "Join and see my place in line"
    : payNext && getMembership(draft.plan).price > 0
      ? "Continue to payment"
      : "Create my profile";

  function go(to: number) {
    setErrors({});
    setStep(to);
    requestAnimationFrame(() => {
      headingRef.current?.focus();
      headingRef.current?.scrollIntoView({ block: "nearest", behavior: "smooth" });
    });
  }

  async function next(e: FormEvent) {
    e.preventDefault();
    const parsed = current.schema.safeParse(draftToInput(draft));
    const extra: Record<string, string> = step === 0 ? checkBasics(draft, password) : {};
    if (!parsed.success || Object.keys(extra).length) {
      const found = { ...(parsed.success ? {} : issues(parsed.error)), ...extra };
      setErrors(found);
      const first = Object.keys(found)[0];
      document
        .querySelector<HTMLElement>(`[data-field="${first}"] input, [data-field="${first}"] select, [data-field="${first}"] button`)
        ?.focus();
      return;
    }
    if (!last) return go(step + 1);

    setBusy(true);
    // Cleared first, so the same reason twice is shown twice.
    setFailure("");
    // Anything unexpected must hand the form back, not leave the button spinning.
    const outcome = await finish(draft, password).catch(() => ({ errors: undefined, failure: "Something went wrong. Please try again." }));
    if (outcome) {
      setBusy(false);
      setFailure(outcome.failure ?? "");
      const found = outcome.errors ?? {};
      const first = Object.keys(found)[0];
      if (first) {
        setStep(stepOf(first));
        setErrors(found);
      }
    }
  }

  const props = { value: draft, onChange: (p: Partial<MemberDraft>) => setDraft((d) => ({ ...d, ...p })), errors };

  return (
    <div className="rounded-[1.125rem] border border-line bg-paper p-5 sm:p-8">
      <ol aria-label="Steps" className="grid grid-cols-5 gap-2">
        {STEPS.map((s, i) => (
          <li key={s.title} aria-current={i === step ? "step" : undefined} className="flex flex-col gap-2">
            <span className={cn("h-1.5 rounded-full transition-colors duration-500", i <= step ? "bg-ink" : "bg-line")} />
            <span className={cn("hidden text-xs font-medium sm:flex sm:items-center sm:gap-1", i === step ? "text-fg" : "text-mute")}>
              {i < step && <Check aria-hidden className="size-3.5" />}
              {s.short}
            </span>
          </li>
        ))}
      </ol>

      <form noValidate onSubmit={next} className="mt-8">
        {failure && (
          <p ref={failureRef} role="alert" className="mb-6 flex items-start gap-2 rounded-xl bg-[#fdecea] px-3.5 py-3 text-sm font-medium text-danger">
            <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
            {failure}
          </p>
        )}
        <p className="text-sm font-medium text-mute">
          Step {step + 1} of {STEPS.length}
        </p>
        <h2 ref={headingRef} tabIndex={-1} className="mt-1 font-display text-3xl font-bold tracking-[-0.04em] outline-none">
          {current.title}
        </h2>
        <p className="mt-2 mb-7 text-ink-soft">{current.intro}</p>

        <div key={step} className="animate-rise">
          {step === 0 && (
            <>
              <BasicsSection {...props} lockEmail={lockEmail} phoneRequired={phoneRequired} />
              {withPassword && (
                <div data-field="password" className="mt-4">
                  <PasswordInput
                    label="Create a password"
                    autoComplete="new-password"
                    hint="At least 8 characters, with a letter and a number. You will use it to sign in."
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    error={errors.password}
                  />
                </div>
              )}
            </>
          )}
          {step === 1 && <SkillsSection {...props} />}
          {step === 2 && <CredentialsSection {...props} />}
          {step === 3 && <AvailabilitySection {...props} />}
          {step === 4 && <PlanSection {...props} />}
        </div>

        {last && (
          <p className="mt-6 text-sm text-mute">
            By joining you agree to our{" "}
            <Link href="/terms" className="underline underline-offset-2 hover:text-ink">Terms</Link> and{" "}
            <Link href="/privacy" className="underline underline-offset-2 hover:text-ink">Privacy Policy</Link>.
          </p>
        )}
        {last && withPassword && (
          <p className="mt-2 text-sm text-mute">
            This is a demo, so your membership starts straight away and no payment is taken.
          </p>
        )}

        <div className="mt-8 flex flex-col-reverse gap-2 border-t border-line pt-6 sm:flex-row sm:justify-between">
          {step > 0 ? (
            <Button variant="outline" size="lg" onClick={() => go(step - 1)}>
              <ArrowLeft aria-hidden className="size-4" />
              Back
            </Button>
          ) : (
            <span />
          )}
          <Button type="submit" size="lg" busy={busy}>
            {busy ? "Creating your profile" : last ? finishLabel : "Continue"}
            {!busy && <ArrowRight aria-hidden className="size-4" />}
          </Button>
        </div>
      </form>
      {withPassword && (
        <p className="mt-6 text-center text-sm text-ink-soft">
          Already have an account?{" "}
          <Link href="/signin?next=/account" className="font-medium text-ink underline underline-offset-4">
            Sign in
          </Link>
        </p>
      )}
    </div>
  );
}

/** Demo mode: the in-browser store, exactly as before. */
function DemoJoinWizard() {
  const router = useRouter();
  return (
    <Wizard
      withPassword
      checkBasics={(draft, password) => {
        const extra: Record<string, string> = {};
        const pw = passwordSchema.safeParse(password);
        if (!pw.success) extra.password = pw.error.issues[0].message;
        if (memberBasicsSchema.safeParse(draftToInput(draft)).success && platform.emailTaken(draft.email))
          extra.email = "An account already uses this email. Sign in instead.";
        return extra;
      }}
      finish={async (draft, password) => {
        const input = draftToInput(draft) as unknown as Parameters<typeof platform.joinAsMember>[0];
        await platform.joinAsMember(input, password);
        router.push("/account?welcome=1");
      }}
    />
  );
}

/** The profile as POST /v1/members takes it. Credentials are added one by one after. */
function toNewMember(draft: MemberDraft): NewMemberBody {
  // Every step has passed its schema by now, so the fields are filled in.
  const { credentials: _credentials, ...rest } = draftToInput(draft);
  return { ...rest, name: rest.name.trim(), email: rest.email.trim(), phone: rest.phone.trim() } as NewMemberBody;
}

/**
 * Clerk: sign up first (in place of the password field), then the same five
 * steps. Finishing creates the profile with POST /v1/members and adds each
 * certificate with POST /v1/me/credentials. Proof files are added later from
 * the profile page.
 */
function ClerkJoinWizard() {
  const router = useRouter();
  const me = useAccount();
  const { getToken } = useAuth();
  const created = useRef(false);
  const added = useRef(new Set<string>());
  const keepAs = `jobrotator:join:${me.email}`;
  const payNext = useCheckoutConfig().data?.enabled ?? false;

  // Someone who already has a profile has nothing to join. Once this wizard
  // has created the profile, the new role must not trigger this redirect:
  // finishing (certificates, then the welcome page) is in charge.
  const [joined, setJoined] = useState(false);
  useEffect(() => {
    if (joined) return;
    if (me.ready && me.role) router.replace(ROLE_HOME[me.role]);
  }, [joined, me.ready, me.role, router]);

  if (me.signedIn && me.error) {
    return (
      <div className="rounded-[1.125rem] border border-line bg-paper p-5 sm:p-8">
        <AccountError message={me.error} onRetry={me.retry} />
      </div>
    );
  }

  if (me.ready && !me.signedIn) {
    return (
      <div className="rounded-[1.125rem] border border-line bg-paper p-5 sm:p-8">
        <h2 className="font-display text-3xl font-bold tracking-[-0.04em]">Create your account</h2>
        <p className="mt-2 mb-7 text-ink-soft">
          Start with your email and a password. Then tell us about your skills and when you can work.
        </p>
        <ClerkSignUpStep returnTo="/join" />
        <p className="mt-6 text-center text-sm text-ink-soft">
          Already have an account?{" "}
          <Link href="/signin?next=/account" className="font-medium text-ink underline underline-offset-4">
            Sign in
          </Link>
        </p>
      </div>
    );
  }
  // After joining, keep the wizard on screen (a certificate may still need a retry).
  if (!joined && (!me.ready || me.role)) {
    return <div role="status" aria-label="Loading" className="h-[36rem] skeleton rounded-[1.125rem]" />;
  }

  return (
    <Wizard
      withPassword={false}
      lockEmail
      phoneRequired
      payNext={payNext}
      initial={{ name: me.name, email: me.email }}
      keepAs={keepAs}
      checkBasics={(draft): Record<string, string> =>
        PHONE.test(draft.phone.trim()) ? {} : { phone: "Enter a phone number with 7 to 20 digits, for example 416-555-0100." }
      }
      finish={async (draft) => {
        const token = () => getToken();
        // A retry after a certificate failed must not try to join a second time.
        if (!created.current) {
          const res = await createMember(token, toNewMember(draft));
          if (!res.ok) return { errors: res.errors, failure: res.message };
          created.current = true;
          setJoined(true);
          // Pick up the new role now, so the header and redirects stop treating them as new.
          await me.refresh();
        }
        const missed: string[] = [];
        for (const c of draft.credentials) {
          if (added.current.has(c.id)) continue;
          const res = await addCredential(token, {
            kind: c.kind,
            name: c.name.trim(),
            issuer: c.issuer.trim(),
            year: c.year.trim(),
            expires: c.expires || null,
          });
          if (res.ok) added.current.add(c.id);
          else missed.push(c.name.trim());
        }
        if (missed.length)
          return {
            failure: `Your profile is saved, but we could not add ${missed.join(", ")}. Try again, or add it later from your profile.`,
          };
        try {
          sessionStorage.removeItem(keepAs);
        } catch {
          // Nothing was kept.
        }
        router.push("/account?welcome=1");
      }}
    />
  );
}

export const JoinWizard = clerkEnabled ? ClerkJoinWizard : DemoJoinWizard;
