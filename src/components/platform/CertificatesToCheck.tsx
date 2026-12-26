"use client";

import { BadgeCheck, CircleX } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { shortDate } from "@/lib/platform/format";
import { useSave } from "@/lib/useSave";
import { Panel, PanelTitle } from "./ui";

export type CertificateToCheck = {
  id: string;
  memberId: string;
  member: string;
  name: string;
  issuer: string;
  year: string;
  expires: string | null;
  /** The button that opens the uploaded proof. */
  proof?: ReactNode;
};

const REASON_MIN = 5;
const REASON_MAX = 300;

/**
 * Certificates with proof attached that nobody has looked at. Saying no needs
 * a reason, which the member reads so they can send a better one.
 */
export function CertificatesToCheck({
  waiting,
  onAnswer,
}: {
  waiting: CertificateToCheck[];
  onAnswer: (certificate: CertificateToCheck, verified: boolean, reason?: string) => void | Promise<unknown>;
}) {
  if (waiting.length === 0) return null;
  return (
    <Panel>
      <PanelTitle>
        {waiting.length} {waiting.length === 1 ? "certificate" : "certificates"} to check
      </PanelTitle>
      <ul className="flex flex-col divide-y divide-line">
        {waiting.map((c) => (
          <Row key={c.id} certificate={c} onAnswer={onAnswer} />
        ))}
      </ul>
    </Panel>
  );
}

function Row({
  certificate: c,
  onAnswer,
}: {
  certificate: CertificateToCheck;
  onAnswer: (certificate: CertificateToCheck, verified: boolean, reason?: string) => void | Promise<unknown>;
}) {
  const [asking, setAsking] = useState(false);
  const [reason, setReason] = useState("");
  const [short, setShort] = useState(false);
  const { save, busyWith, busy, error } = useSave();

  function refuse(e: FormEvent) {
    e.preventDefault();
    const clean = reason.trim();
    setShort(clean.length < REASON_MIN);
    if (clean.length >= REASON_MIN) void save(() => onAnswer(c, false, clean), { key: "no", done: `${c.member} can see why and send a better one.` });
  }

  return (
    <li className="py-4 first:pt-0 last:pb-0">
      <div className="flex flex-wrap items-center justify-between gap-x-6 gap-y-3">
        <div className="min-w-0">
          <p className="font-medium text-fg">{c.name}</p>
          <p className="text-sm text-ink-soft">
            {[c.member, c.issuer, c.year, c.expires && `valid until ${shortDate(c.expires, true)}`].filter(Boolean).join(" · ")}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {c.proof}
          <Button size="sm" busy={busyWith === "yes"} disabled={busy} aria-label={`Accept ${c.name} for ${c.member}`} onClick={() => void save(() => onAnswer(c, true), { key: "yes", done: `${c.member}'s ${c.name} is checked.` })}>
            <BadgeCheck aria-hidden className="size-3.5" />
            It is right
          </Button>
          <Button size="sm" variant="ghost" disabled={busy} aria-expanded={asking} aria-label={`Do not accept ${c.name} for ${c.member}`} onClick={() => setAsking((v) => !v)}>
            <CircleX aria-hidden className="size-3.5" />
            Not accepted
          </Button>
        </div>
      </div>
      {asking && (
        <form noValidate onSubmit={refuse} className="mt-3 flex animate-rise flex-col gap-3 rounded-xl bg-surface p-4">
          <Textarea
            label="What is wrong with it?"
            hint={`${c.member} reads this, so say what to send instead.`}
            rows={2}
            maxLength={REASON_MAX}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            error={short ? "Write a few words, so they know what to fix." : undefined}
          />
          <div className="flex flex-wrap gap-2">
            <Button type="submit" size="sm" busy={busyWith === "no"} disabled={busy}>
              {busyWith === "no" ? "Sending..." : "Tell them"}
            </Button>
            <Button size="sm" variant="ghost" disabled={busy} onClick={() => setAsking(false)}>
              Cancel
            </Button>
          </div>
        </form>
      )}
      {error && (
        <div className="mt-3">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </li>
  );
}
