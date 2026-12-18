"use client";

import { ArrowLeft, ArrowRight, Check, LoaderCircle } from "lucide-react";
import Link from "next/link";
import { PasswordInput } from "@/components/auth/PasswordInput";
import { useRouter } from "next/navigation";
import { useRef, useState, type FormEvent } from "react";
import type { z } from "zod";
import { Button } from "@/components/ui/Button";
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

const STEPS: { title: string; short: string; intro: string; schema: z.ZodType }[] = [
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

export function JoinWizard() {
  const router = useRouter();
  const [step, setStep] = useState(0);
  const [draft, setDraft] = useState<MemberDraft>(emptyDraft);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const headingRef = useRef<HTMLHeadingElement>(null);
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);

  const current = STEPS[step];
  const last = step === STEPS.length - 1;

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
    const extra: Record<string, string> = {};
    if (step === 0) {
      const pw = passwordSchema.safeParse(password);
      if (!pw.success) extra.password = pw.error.issues[0].message;
      if (parsed.success && platform.emailTaken(draft.email)) extra.email = "An account already uses this email. Sign in instead.";
    }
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

    const input = draftToInput(draft) as unknown as Parameters<typeof platform.joinAsMember>[0];
    setBusy(true);
    await platform.joinAsMember(input, password);
    router.push("/account?welcome=1");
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
              <BasicsSection {...props} />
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
        {last && (
          <p className="mt-2 text-sm text-mute">
            In the demo your membership starts straight away. When the backend is live, this step takes
            the monthly payment securely with Stripe.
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
          <Button type="submit" size="lg" disabled={busy}>
            {busy && <LoaderCircle aria-hidden className="size-4 animate-spin" />}
            {busy ? "Creating your profile" : last ? "Join and see my place in line" : "Continue"}
            {!busy && <ArrowRight aria-hidden className="size-4" />}
          </Button>
        </div>
      </form>
      <p className="mt-6 text-center text-sm text-ink-soft">
        Already have an account?{" "}
        <Link href="/signin?next=/account" className="font-medium text-ink underline underline-offset-4">
          Sign in
        </Link>
      </p>
    </div>
  );
}
