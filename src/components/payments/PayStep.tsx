"use client";

import { Check, LoaderCircle } from "lucide-react";
import { useState } from "react";
import { draftFromMember, PlanSection } from "@/components/platform/MemberFields";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { getMembership, MEMBERSHIP_FEATURES } from "@/lib/platform/membership";
import { payMembership, updateMember, type ApiMember } from "@/lib/platform/remote";
import { useSave } from "@/lib/useSave";
import { PayButton, StripeNote, TestModeNote } from "./PayButton";

/** The first thing asked of a new member: pay for the plan they picked, change it, or leave it for later. */
export function PayStep({
  member,
  confirming,
  testMode,
  onLater,
}: {
  member: ApiMember;
  /** Just back from Stripe, and the payment is still being checked. */
  confirming: boolean;
  testMode: boolean;
  onLater: () => void;
}) {
  const [choosing, setChoosing] = useState(false);
  const plan = getMembership(member.plan);

  if (confirming)
    return (
      <p role="status" className="flex items-center gap-2.5 text-ink-soft">
        <LoaderCircle aria-hidden className="size-4 animate-spin" />
        Confirming your payment
      </p>
    );
  if (choosing) return <ChangePlan member={member} onDone={() => setChoosing(false)} />;

  return (
    <div className="flex flex-col gap-5">
      <div className="rounded-[0.875rem] bg-surface p-5">
        <div className="flex flex-wrap items-start justify-between gap-x-6 gap-y-2">
          <div>
            <p className="font-display text-xl font-bold tracking-[-0.03em] text-fg">{plan.name} membership</p>
            <p className="text-sm text-ink-soft">{plan.who}</p>
          </div>
          <p className="font-display text-2xl font-bold tracking-[-0.03em] text-fg tabular-nums">
            ${plan.price}
            <span className="font-sans text-sm font-normal tracking-normal text-mute"> a month</span>
          </p>
        </div>
        <ul className="mt-4 grid gap-x-6 gap-y-2 border-t border-line pt-4 text-sm text-ink-soft sm:grid-cols-2">
          {MEMBERSHIP_FEATURES.map((f) => (
            <li key={f} className="flex items-start gap-2">
              <Check aria-hidden className="mt-0.5 size-4 shrink-0 text-ink" />
              {f}
            </li>
          ))}
        </ul>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <PayButton checkout={payMembership}>Pay ${plan.price} a month</PayButton>
        <Button variant="outline" onClick={() => setChoosing(true)}>
          Change plan
        </Button>
        <Button variant="ghost" onClick={onLater}>
          Pay later
        </Button>
      </div>
      <div className="flex flex-col gap-1.5">
        <p className="text-sm text-mute">You can cancel at any time. Paying more never moves anyone up the line.</p>
        <StripeNote />
      </div>
      {testMode && <TestModeNote />}
    </div>
  );
}

function ChangePlan({ member, onDone }: { member: ApiMember; onDone: () => void }) {
  const [draft, setDraft] = useState(() => draftFromMember(member));
  const { save, busy, error } = useSave();
  const next = getMembership(draft.plan);
  return (
    <div className="flex flex-col gap-5">
      <PlanSection
        value={draft}
        errors={{}}
        current={member.plan}
        currentLabel="Your plan"
        onChange={(p) => setDraft((d) => ({ ...d, ...p }))}
      />
      <div className="flex flex-wrap gap-2">
        <Button
          busy={busy}
          disabled={draft.plan === member.plan}
          onClick={async () => {
            if (await save(() => updateMember({ plan: draft.plan }), { done: `You are on the ${next.name} plan now.` })) onDone();
          }}
        >
          {busy ? "Switching..." : draft.plan === member.plan ? "Pick another plan" : `Switch to ${next.name}`}
        </Button>
        <Button variant="ghost" disabled={busy} onClick={onDone}>
          Cancel
        </Button>
      </div>
      {error && <FormMessage status="error" message={error} />}
    </div>
  );
}
