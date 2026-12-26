"use client";

import { useUser } from "@clerk/nextjs";
import { isClerkAPIResponseError } from "@clerk/nextjs/errors";
import { CircleCheck, CreditCard, MessageSquareText, PenLine, ShieldCheck } from "lucide-react";
import { useRef, useState, type FormEvent, type ReactNode } from "react";
import { Letter } from "@/components/illustrations/Spots";
import { PayStep } from "@/components/payments/PayStep";
import { useCheckoutReturn } from "@/components/payments/useCheckoutReturn";
import { Button } from "@/components/ui/Button";
import { Input } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/format";
import { SAMPLE_AGREEMENT } from "@/lib/platform/agreement";
import { shortDate } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { formatPhone, toE164 } from "@/lib/platform/phone";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";
import {
  confirmPhone,
  signAgreement,
  updateMember,
  useAgreement,
  useCheckoutConfig,
  useMySubscription,
  type ApiMember,
} from "@/lib/platform/remote";
import { DUPLICATE_PHONE, platform } from "@/lib/platform/store";
import type { Agreement, Member } from "@/lib/platform/types";
import { AgreementText } from "./AgreementText";
import { toast } from "@/lib/toast";
import { DashboardSkeleton, SignOutButton } from "./PlatformShell";
import { Panel } from "./ui";

/** What the phone step does, from Clerk's text codes or the demo's stand-in. */
type PhoneActions = {
  /** Sends a code. "confirmed" when no code is needed: Clerk already confirmed this number. */
  send: () => Promise<"sent" | "confirmed">;
  check: (code: string) => Promise<void>;
  change: (phone: string) => Promise<void>;
};

/** API: the phone is confirmed by a text from Clerk, then the API checks with Clerk itself. */
export function RemoteFinishJoining({ member, onLater, onSigned }: { member: ApiMember; onLater: () => void; onSigned: () => void }) {
  const { user } = useUser();
  const agreement = useAgreement();
  const checkout = useCheckoutConfig();
  const billing = useMySubscription();
  const back = useCheckoutReturn();
  // The Clerk phone number a code was sent to, kept between sending and checking.
  const pending = useRef<NonNullable<typeof user>["phoneNumbers"][number] | null>(null);

  const actions: PhoneActions = {
    async send() {
      const e164 = toE164(member.phone);
      if (!user) throw new Error("Please sign in again.");
      if (!e164) throw new Error("Add a phone number with its area code first.");
      try {
        let phone = user.phoneNumbers.find((p) => toE164(p.phoneNumber) === e164);
        if (phone?.verification.status === "verified") {
          await confirmPhone(member.phone);
          return "confirmed";
        }
        phone ??= await user.createPhoneNumber({ phoneNumber: e164 });
        await phone.prepareVerification();
        pending.current = phone;
        return "sent";
      } catch (e) {
        throw clerkError(e);
      }
    },
    async check(code) {
      const phone = pending.current;
      if (!phone) throw new Error("Send a code first.");
      try {
        const done = await phone.attemptVerification({ code });
        if (done.verification.status !== "verified") throw new Error("That code did not work. Send a new one and try again.");
      } catch (e) {
        throw clerkError(e);
      }
      await confirmPhone(member.phone);
    },
    async change(phone) {
      await updateMember({ phone });
    },
  };

  // The steps are counted, so wait until it is known whether paying is one of them.
  if ((!checkout.data && !checkout.error) || (!billing.data && !billing.error)) return <DashboardSkeleton role="member" />;
  const { price } = getMembership(member.plan);
  const paid = !!billing.data?.subscription?.live;

  return (
    <FinishJoining
      name={member.name}
      phone={member.phone}
      phoneConfirmed={!!member.phoneVerifiedAt}
      signed={!!member.agreement}
      payment={
        checkout.data?.enabled && billing.data && (paid || price > 0)
          ? {
              paid,
              paidText: `Paid. Your ${getMembership(member.plan).name} membership is $${price} a month.`,
              step: (onPayLater) => (
                <PayStep
                  member={member}
                  confirming={back.checking || (!!back.result?.paid && back.result.kind === "membership")}
                  testMode={checkout.data?.testMode ?? false}
                  onLater={onPayLater}
                />
              ),
            }
          : undefined
      }
      agreement={agreement.data}
      agreementFailed={agreement.error}
      phoneActions={actions}
      onSign={async (version, name) => {
        await signAgreement(version, name);
        onSigned();
      }}
      onLater={onLater}
    />
  );
}

/** Demo: no text is sent, any six digits confirm. One account per number still holds. */
export function DemoFinishJoining({ member, onLater }: { member: Member; onLater: () => void }) {
  const actions: PhoneActions = {
    async send() {
      if (!toE164(member.phone)) throw new Error("Add a phone number with its area code first.");
      return "sent";
    },
    async check() {
      const res = platform.confirmPhone(member.id, member.phone);
      if (!res.ok) throw new Error(res.message);
    },
    async change(phone) {
      platform.updateMember(member.id, { phone });
    },
  };

  return (
    <FinishJoining
      name={member.name}
      phone={member.phone}
      phoneConfirmed={!!member.phoneVerifiedAt}
      signed={!!member.agreement}
      agreement={SAMPLE_AGREEMENT}
      phoneActions={actions}
      onSign={(version, name) => platform.signAgreement(member.id, version, name)}
      onLater={onLater}
      demo
    />
  );
}

/** Clerk's errors in words a member can act on. */
function clerkError(e: unknown): Error {
  if (!isClerkAPIResponseError(e)) return e instanceof Error ? e : new Error("Something went wrong. Please try again.");
  const first = e.errors[0];
  switch (first?.code) {
    case "form_identifier_exists":
      return new Error(DUPLICATE_PHONE);
    case "form_code_incorrect":
      return new Error("That code is not right. Check the text and try again.");
    case "verification_expired":
      return new Error("That code has expired. Send a new one.");
    case "verification_failed":
      return new Error("Too many tries with that code. Send a new one.");
    case "form_param_format_invalid":
      return new Error("That does not look like a mobile number. Check it and try again.");
    case "form_param_unknown":
    case "feature_not_enabled":
      return new Error("Confirming phone numbers by text is not switched on yet. Please contact us and we will sort it out.");
  }
  return new Error(first?.longMessage ?? first?.message ?? "Something went wrong. Please try again.");
}

/**
 * The steps between signing up and joining the lines: pay for the membership,
 * confirm a phone number (when that is on) and sign the agreement. Shown in
 * place of the dashboard until they have signed; "Look around first" shows the
 * dashboard with a reminder instead. Paying can be left for later, because
 * only signing decides whether someone is offered work.
 */
function FinishJoining({
  name,
  phone,
  phoneConfirmed,
  signed,
  payment,
  agreement,
  agreementFailed,
  phoneActions,
  onSign,
  onLater,
  demo = false,
}: {
  name: string;
  phone: string;
  phoneConfirmed: boolean;
  signed: boolean;
  /** Left out when there is nothing to pay: a free plan, payments switched off, or the demo. */
  payment?: { paid: boolean; paidText: string; step: (onPayLater: () => void) => ReactNode };
  agreement: Agreement | undefined;
  agreementFailed?: unknown;
  phoneActions: PhoneActions;
  onSign: (version: number, signedName: string) => unknown;
  onLater: () => void;
  demo?: boolean;
}) {
  const e164 = toE164(phone);
  const [payLater, setPayLater] = useState(false);
  const toPay = !!payment && !payment.paid && !payLater;
  const left = Number(toPay) + Number(PHONE_CHECK && !phoneConfirmed) + Number(!signed);
  const phoneStep = payment ? 2 : 1;
  const signStep = phoneStep + Number(PHONE_CHECK);

  return (
    <div className="mt-5">
      <section className="on-ink relative overflow-hidden rounded-[1.25rem] bg-[linear-gradient(135deg,var(--color-ink)_0%,var(--color-ink-2)_55%,var(--color-ink-3)_100%)] p-6 text-paper sm:p-8">
        <div
          aria-hidden
          className="pointer-events-none absolute inset-0 [background-image:radial-gradient(rgb(255_255_255/0.12)_1px,transparent_1.4px)] [background-size:20px_20px] [mask-image:linear-gradient(to_bottom_left,#000,transparent_60%)]"
        />
        <div className="relative flex flex-wrap items-start justify-between gap-4">
          <div className="max-w-2xl">
            <p className="text-sm text-white/70">Welcome to Job Rotator, {name.split(" ")[0]}</p>
            <h1 className="mt-0.5 font-display text-[clamp(1.9rem,3.6vw,2.6rem)] leading-[1.04] font-bold tracking-[-0.035em]">
              {left === 3 ? "Three steps" : left === 2 ? "Two steps" : "One step"} and you are in line
            </h1>
            <p className="mt-2 text-white/80">
              {toPay && "Start with your membership. "}
              One account per person and the same rules for everyone keep the line fair, and nobody is offered work until{" "}
              {PHONE_CHECK ? "they have confirmed their phone and signed." : "they have signed."} It takes about{" "}
              {left > 1 ? "two minutes" : "a minute"}.
            </p>
          </div>
          <SignOutButton />
        </div>
        <ol className="relative mt-6 flex flex-wrap gap-2">
          {payment && <StepPill n={1} done={payment.paid} label="Pay for your membership" />}
          {PHONE_CHECK && <StepPill n={phoneStep} done={phoneConfirmed} label="Confirm your phone" />}
          <StepPill n={signStep} done={signed} label="Sign the member agreement" />
        </ol>
      </section>

      <div className="mt-6 grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <div className="flex min-w-0 flex-col gap-6">
          {payment && (
            <StepPanel n={1} title="Pay for your membership" done={payment.paid} doneText={payment.paidText}>
              {payLater ? (
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <p className="text-ink-soft">You left this for later.</p>
                  <Button size="sm" variant="outline" onClick={() => setPayLater(false)}>
                    Pay now
                  </Button>
                </div>
              ) : (
                payment.step(() => setPayLater(true))
              )}
            </StepPanel>
          )}
          {PHONE_CHECK && (
            <StepPanel
              n={phoneStep}
              waiting={toPay}
              title="Confirm your phone number"
              done={phoneConfirmed}
              doneText={e164 ? `${formatPhone(e164)} is confirmed.` : "Your number is confirmed."}
            >
              <PhoneStep phone={phone} actions={phoneActions} demo={demo} />
            </StepPanel>
          )}
          <StepPanel n={signStep} title="Sign the member agreement" done={signed} doneText="Signed. Thank you." waiting={toPay}>
            <SignStep name={name} agreement={agreement} failed={agreementFailed} onSign={onSign} />
          </StepPanel>
        </div>

        <aside aria-label="Why we ask" className="flex flex-col gap-4 lg:sticky lg:top-24">
          <Panel>
            <Letter className="mx-auto -mt-2 mb-2 w-40" />
            <h2 className="font-display text-lg font-bold tracking-[-0.02em] text-fg">Why we ask</h2>
            <ul className="mt-3 flex flex-col gap-3 text-sm text-ink-soft">
              {payment && (
                <li className="flex gap-2.5">
                  <CreditCard aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" />
                  Your membership shows you your place in line for every opening that fits you.
                </li>
              )}
              {PHONE_CHECK && (
                <li className="flex gap-2.5">
                  <ShieldCheck aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" />
                  One confirmed number per person stops anyone joining twice to get ahead in line.
                </li>
              )}
              <li className="flex gap-2.5">
                <PenLine aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" />
                The agreement sets out what you and Job Rotator each promise. You can read it again from your profile.
              </li>
              <li className="flex gap-2.5">
                <CircleCheck aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" />
                Once {PHONE_CHECK ? "you have confirmed your phone and signed" : "you have signed"}, your profile shows a check mark, and your member card shows companies you are verified.
              </li>
            </ul>
            <div className="mt-5 border-t border-line pt-4">
              <Button variant="outline" size="sm" className="w-full" onClick={onLater}>
                Look around first
              </Button>
              <p className="mt-2 text-xs text-mute">You can finish later. You will not be offered work until you have signed.</p>
            </div>
          </Panel>
        </aside>
      </div>
    </div>
  );
}

function StepPill({ n, done, label }: { n: number; done: boolean; label: string }) {
  return (
    <li
      className={cn(
        "inline-flex h-9 items-center gap-2 rounded-full pr-3.5 pl-1.5 text-sm font-medium",
        done ? "bg-[#e6f4ec] text-success" : "bg-white/10 text-paper ring-1 ring-white/20",
      )}
    >
      <span
        className={cn(
          "grid size-6 place-items-center rounded-full text-xs font-semibold",
          done ? "bg-success text-paper" : "bg-paper text-ink",
        )}
      >
        {done ? <CircleCheck aria-hidden className="size-4" /> : n}
      </span>
      {label}
      <span className="sr-only">{done ? ", done" : ", to do"}</span>
    </li>
  );
}

function StepPanel({
  n,
  title,
  done,
  doneText,
  waiting = false,
  children,
}: {
  n: number;
  title: string;
  done: boolean;
  doneText: string;
  /** The step before it comes first, so this one stays closed. */
  waiting?: boolean;
  children: ReactNode;
}) {
  return (
    <Panel className={cn(done && "bg-surface/60")}>
      <h2 className="flex items-center gap-3 font-display text-xl font-bold tracking-[-0.03em] text-fg">
        <span
          className={cn(
            "grid size-8 shrink-0 place-items-center rounded-full text-sm font-semibold",
            done ? "bg-success text-paper" : waiting ? "bg-surface text-fg" : "bg-ink text-paper",
          )}
        >
          {done ? <CircleCheck aria-hidden className="size-5" /> : n}
        </span>
        {title}
      </h2>
      {done || waiting ? (
        <p className="mt-2 pl-11 text-ink-soft">{done ? doneText : "This comes next."}</p>
      ) : (
        <div className="mt-4 sm:pl-11">{children}</div>
      )}
    </Panel>
  );
}

function PhoneStep({ phone, actions, demo }: { phone: string; actions: PhoneActions; demo: boolean }) {
  const e164 = toE164(phone);
  const [stage, setStage] = useState<"start" | "change" | "code">(e164 ? "start" : "change");
  const [draft, setDraft] = useState(phone);
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [fieldError, setFieldError] = useState("");

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  const sendCode = () =>
    run(async () => {
      if ((await actions.send()) === "sent") {
        setCode("");
        setStage("code");
      }
    });

  function saveNumber(e: FormEvent) {
    e.preventDefault();
    if (!toE164(draft)) {
      setFieldError("Enter a mobile number with its area code, for example 416-555-0100.");
      return;
    }
    setFieldError("");
    void run(async () => {
      await actions.change(draft.trim());
      setStage("start");
    });
  }

  function checkCode(e: FormEvent) {
    e.preventDefault();
    void run(async () => {
      await actions.check(code);
      toast("Your phone number is confirmed.");
    });
  }

  return (
    <div className="flex max-w-xl flex-col gap-4">
      {stage === "start" && e164 && (
        <>
          <p className="text-ink-soft">
            We will text a six-digit code to <strong className="font-semibold text-fg">{formatPhone(e164)}</strong>. Standard
            text rates may apply.
          </p>
          <div className="flex flex-wrap gap-2">
            <Button onClick={sendCode} busy={busy}>
              <MessageSquareText aria-hidden className="size-4" />
              {busy ? "Sending..." : "Text me a code"}
            </Button>
            <Button
              variant="ghost"
              disabled={busy}
              onClick={() => {
                setDraft(phone);
                setStage("change");
              }}
            >
              Use a different number
            </Button>
          </div>
        </>
      )}

      {stage === "change" && (
        <form onSubmit={saveNumber} noValidate className="flex flex-col gap-4">
          <Input
            label="Mobile number"
            type="tel"
            autoComplete="tel"
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            hint="Ten digits for Canada and the US. Other countries: start with + and the country code."
            error={fieldError}
          />
          <div className="flex flex-wrap gap-2">
            <Button type="submit" busy={busy} disabled={!draft.trim()}>
              {busy ? "Saving..." : "Save number"}
            </Button>
            {e164 && (
              <Button variant="ghost" disabled={busy} onClick={() => setStage("start")}>
                Cancel
              </Button>
            )}
          </div>
        </form>
      )}

      {stage === "code" && e164 && (
        <form onSubmit={checkCode} noValidate className="flex flex-col gap-4">
          <p className="text-ink-soft">
            We sent a code to <strong className="font-semibold text-fg">{formatPhone(e164)}</strong>. It can take a minute to
            arrive.
          </p>
          {demo && (
            <p className="rounded-xl bg-accent/40 px-4 py-3 text-sm text-fg">
              This is the demo, so no text is sent. Enter any six digits.
            </p>
          )}
          <Input
            label="Six-digit code"
            inputMode="numeric"
            autoComplete="one-time-code"
            value={code}
            onChange={(e) => setCode(e.target.value.replace(/\D/g, "").slice(0, 6))}
            fieldClassName="max-w-56"
            className="tracking-[0.3em] tabular-nums"
          />
          <div className="flex flex-wrap gap-2">
            <Button type="submit" busy={busy} disabled={code.length !== 6}>
              {busy ? "Checking..." : "Confirm number"}
            </Button>
            <Button variant="ghost" disabled={busy} onClick={sendCode}>
              Send a new code
            </Button>
            <Button variant="ghost" disabled={busy} onClick={() => setStage("change")}>
              Change the number
            </Button>
          </div>
        </form>
      )}

      {error && <FormMessage status="error" message={error} />}
    </div>
  );
}

const nameKey = (s: string) => s.trim().replace(/\s+/g, " ").toLowerCase();

function SignStep({
  name,
  agreement,
  failed,
  onSign,
}: {
  name: string;
  agreement: Agreement | undefined;
  failed?: unknown;
  onSign: (version: number, signedName: string) => unknown;
}) {
  const [typed, setTyped] = useState("");
  const [fieldError, setFieldError] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  if (!agreement)
    return failed ? (
      <FormMessage status="error" message="We could not load the agreement. Reload the page to try again." />
    ) : (
      <Skeleton className="h-72" />
    );

  async function sign(e: FormEvent) {
    e.preventDefault();
    if (nameKey(typed) !== nameKey(name)) {
      setFieldError(`Type your full name as it is on your profile: ${name}`);
      return;
    }
    setFieldError("");
    setError("");
    setBusy(true);
    try {
      await onSign(agreement!.version, typed);
      toast("Signed. Thank you.");
    } catch (err) {
      setError(err instanceof Error && err.message ? err.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex flex-col gap-5">
      <div>
        <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
          <p className="font-medium text-fg">{agreement.title}</p>
          <p className="text-sm text-mute">
            Version {agreement.version}, {shortDate(agreement.publishedAt, true)}
          </p>
        </div>
        <div
          tabIndex={0}
          role="region"
          aria-label={agreement.title}
          className="mt-3 max-h-[26rem] overflow-y-auto rounded-xl border border-line bg-surface/50 p-5 focus-visible:border-ink focus-visible:outline-none sm:p-6"
        >
          <AgreementText body={agreement.body} />
        </div>
      </div>
      <form onSubmit={sign} noValidate className="flex flex-col gap-4">
        <Input
          label="Type your full name to sign"
          autoComplete="name"
          value={typed}
          onChange={(e) => setTyped(e.target.value)}
          hint={`As it is on your profile: ${name}`}
          error={fieldError}
          fieldClassName="max-w-md"
        />
        <div>
          <Button type="submit" busy={busy} disabled={!typed.trim()}>
            <PenLine aria-hidden className="size-4" />
            {busy ? "Signing..." : "Sign the agreement"}
          </Button>
        </div>
        <p className="text-sm text-mute">
          Typing your name and signing counts the same as signing on paper. We keep the version you signed, when you signed it,
          and the device you used.
        </p>
        {error && <FormMessage status="error" message={error} />}
      </form>
    </div>
  );
}
