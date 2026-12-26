"use client";

import { Award, BadgeCheck, CircleAlert, CircleCheck, ExternalLink, FileText, Phone, QrCode as QrIcon, RefreshCw } from "lucide-react";
import Link from "next/link";
import { useState } from "react";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/format";
import { remoteEnabled } from "@/lib/platform";
import { SAMPLE_AGREEMENT } from "@/lib/platform/agreement";
import { cardFromMember, cardUrl, isCardToken } from "@/lib/platform/card";
import { shortDate } from "@/lib/platform/format";
import { resetCard, useAgreement, useCard, useMyCard, type MemberCardView } from "@/lib/platform/remote";
import { platform, usePlatform } from "@/lib/platform/store";
import type { Agreement, Member, SignedAgreement } from "@/lib/platform/types";
import { AgreementText } from "./AgreementText";
import { QrCode } from "./QrCode";
import { Panel, PanelTitle } from "./ui";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";

/* ---------- the member's own panel ---------- */

type PanelProps = { agreement: SignedAgreement; phoneVerifiedAt: string | null };

/** API: the member's checks and their QR card, with the code from the API. */
export function RemoteMemberCardPanel(props: PanelProps) {
  const token = useMyCard();
  return (
    <MemberCardPanel
      {...props}
      token={token.data}
      failed={token.error}
      onReset={async () => {
        await resetCard();
      }}
      signedText={<RemoteSignedText version={props.agreement.version} />}
    />
  );
}

/** Demo: the code lives in the browser store. */
export function DemoMemberCardPanel({ member }: { member: Member }) {
  const [token, setToken] = useState(() => platform.cardToken(member.id));
  return (
    <MemberCardPanel
      agreement={member.agreement!}
      phoneVerifiedAt={member.phoneVerifiedAt}
      token={token}
      onReset={async () => setToken(platform.resetCard(member.id))}
      signedText={<AgreementBody agreement={SAMPLE_AGREEMENT} />}
    />
  );
}

function RemoteSignedText({ version }: { version: number }) {
  const agreement = useAgreement(version);
  if (agreement.data) return <AgreementBody agreement={agreement.data} />;
  return agreement.error ? <FormMessage status="error" message="We could not load the agreement. Please try again." /> : <Skeleton className="h-64" />;
}

function AgreementBody({ agreement }: { agreement: Agreement }) {
  return (
    <>
      <p className="mb-4 text-sm text-mute">
        Version {agreement.version}, published {shortDate(agreement.publishedAt, true)}
      </p>
      <AgreementText body={agreement.body} />
    </>
  );
}

/**
 * The check marks and the QR card. The card opens a page anyone can see, so
 * it says only what handing over a membership card would: first name and
 * last initial, the checks, and certificates staff have checked.
 */
function MemberCardPanel({
  agreement,
  phoneVerifiedAt,
  token,
  failed,
  onReset,
  signedText,
}: PanelProps & {
  token: string | undefined;
  failed?: unknown;
  onReset: () => Promise<void>;
  signedText: React.ReactNode;
}) {
  const [reading, setReading] = useState(false);
  const [confirmReset, setConfirmReset] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function reset() {
    setBusy(true);
    setError("");
    try {
      await onReset();
      setConfirmReset(false);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : "Something went wrong. Please try again.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel>
      <PanelTitle>Your member card</PanelTitle>
      <ul className="-mt-1 flex flex-col gap-2.5">
        <CheckRow icon={FileText} title="Member agreement signed" detail={`Version ${agreement.version}, ${shortDate(agreement.signedAt, true)}`}>
          {" · "}
          <button type="button" onClick={() => setReading(true)} className="font-medium text-ink underline-offset-4 hover:underline">
            Read it
          </button>
        </CheckRow>
        {phoneVerifiedAt && <CheckRow icon={Phone} title="Phone number confirmed" detail={`Since ${shortDate(phoneVerifiedAt, true)}`} />}
      </ul>

      <div className="mt-5 rounded-xl border border-line bg-surface/60 p-4">
        {token ? (
          <div className="flex flex-col items-center text-center">
            <QrCode value={cardUrl(token)} label="QR code for your member card" className="w-44 rounded-lg" />
            <p className="mt-3 text-sm text-ink-soft">
              Show this to a company or to Job Rotator staff. It confirms you are a verified member, without your phone number
              or address.
            </p>
            <div className="mt-3 flex flex-wrap justify-center gap-2">
              <Button size="sm" variant="outline" href={`/card/${token}`} target="_blank" rel="noopener">
                <ExternalLink aria-hidden className="size-4" />
                Open card
              </Button>
              {!confirmReset && (
                <Button size="sm" variant="ghost" onClick={() => setConfirmReset(true)}>
                  <RefreshCw aria-hidden className="size-4" />
                  New code
                </Button>
              )}
            </div>
            {confirmReset && (
              <div className="mt-3 w-full rounded-lg bg-paper p-3 text-left text-sm">
                <p className="text-ink-soft">Your current QR code will stop working at once. Use this if a photo of it was shared.</p>
                <div className="mt-2 flex gap-2">
                  <Button size="sm" onClick={reset} disabled={busy}>
                    {busy ? "Making..." : "Make a new code"}
                  </Button>
                  <Button size="sm" variant="ghost" onClick={() => setConfirmReset(false)} disabled={busy}>
                    Cancel
                  </Button>
                </div>
              </div>
            )}
          </div>
        ) : failed ? (
          <FormMessage status="error" message="We could not load your card. Reload the page to try again." />
        ) : (
          <Skeleton className="mx-auto size-44" />
        )}
        {error && (
          <div className="mt-3">
            <FormMessage status="error" message={error} />
          </div>
        )}
      </div>

      <Modal open={reading} onClose={() => setReading(false)} title="The agreement you signed" className="max-w-2xl">
        <div className="max-h-[65vh] overflow-y-auto pr-1">{signedText}</div>
      </Modal>
    </Panel>
  );
}

function CheckRow({
  icon: Icon,
  title,
  detail,
  children,
}: {
  icon: typeof Phone;
  title: string;
  detail: string;
  children?: React.ReactNode;
}) {
  return (
    <li className="flex items-start gap-3">
      <span className="relative mt-0.5 grid size-9 shrink-0 place-items-center rounded-full bg-[#e6f4ec] text-success">
        <Icon aria-hidden className="size-4" />
        <CircleCheck aria-hidden className="absolute -right-1 -bottom-1 size-4 rounded-full bg-paper text-success" />
      </span>
      <span className="min-w-0 flex-1">
        <span className="block font-medium text-fg">{title}</span>
        <span className="block text-sm text-mute">
          {detail}
          {children}
        </span>
      </span>
    </li>
  );
}

/* ---------- the page the QR code opens ---------- */

/** Public: what scanning a member's QR code shows, from the API or the demo store. */
export function CardPage({ token }: { token: string }) {
  if (!isCardToken(token)) return <CardMissing />;
  return remoteEnabled ? <RemoteCard token={token} /> : <DemoCard token={token} />;
}

function RemoteCard({ token }: { token: string }) {
  const card = useCard(token);
  if (card.data) return <CardView card={card.data} />;
  if (card.error) return <CardMissing />;
  return <Skeleton className="mx-auto h-[30rem] w-full max-w-md rounded-[1.25rem]" />;
}

function DemoCard({ token }: { token: string }) {
  const state = usePlatform();
  if (!state) return <Skeleton className="mx-auto h-[30rem] w-full max-w-md rounded-[1.25rem]" />;
  const member = platform.memberForCard(token);
  return member ? <CardView card={cardFromMember(member)} /> : <CardMissing />;
}

const STATUS: Record<MemberCardView["status"], string> = {
  available: "Available for placements",
  placed: "On a placement now",
  paused: "Not taking offers right now",
  hired: "Hired permanently",
};

export function CardView({ card }: { card: MemberCardView }) {
  const verified = !!card.agreementSignedAt && (card.phoneVerified || !PHONE_CHECK);
  const checkedAt = new Date().toLocaleString("en-CA", { dateStyle: "medium", timeStyle: "short" });
  return (
    <article className="mx-auto w-full max-w-md overflow-hidden rounded-[1.25rem] border border-line bg-paper shadow-pop">
      <header className="on-ink relative bg-[linear-gradient(135deg,var(--color-ink)_0%,var(--color-ink-2)_55%,var(--color-ink-3)_100%)] px-6 pt-6 pb-8 text-paper">
        <p className="flex items-center gap-2 text-sm text-white/75">
          <QrIcon aria-hidden className="size-4" />
          Job Rotator member card
        </p>
        <h1 className="mt-2 flex items-center gap-2 font-display text-[2rem] leading-none font-bold tracking-[-0.035em]">
          {card.name}
          {verified && <BadgeCheck aria-label="Verified member" className="size-7 shrink-0 text-[#8fe0b0]" />}
        </h1>
        <p className="mt-2 text-white/80">Member since {shortDate(card.memberSince, true)}</p>
        <p className="mt-3 inline-flex rounded-full bg-white/10 px-3 py-1 text-sm ring-1 ring-white/20">{STATUS[card.status]}</p>
      </header>
      <div className="px-6 py-6">
        <ul className="flex flex-col gap-3">
          <CardCheck ok={!!card.agreementSignedAt}>
            {card.agreementSignedAt
              ? `Signed the member agreement (version ${card.agreementVersion}) on ${shortDate(card.agreementSignedAt, true)}`
              : "Has not signed the current member agreement"}
          </CardCheck>
          {(card.phoneVerified || PHONE_CHECK) && (
            <CardCheck ok={card.phoneVerified}>
              {card.phoneVerified ? "Phone number confirmed, one account per person" : "Phone number not confirmed yet"}
            </CardCheck>
          )}
        </ul>

        <h2 className="mt-6 text-xs font-semibold tracking-[0.06em] text-mute uppercase">Certificates checked by Job Rotator</h2>
        {card.credentials.length === 0 ? (
          <p className="mt-2 text-sm text-ink-soft">None checked yet.</p>
        ) : (
          <ul className="mt-2.5 flex flex-col gap-2">
            {card.credentials.map((c) => {
              const expired = c.expires !== null && c.expires < new Date().toLocaleDateString("en-CA");
              return (
                <li key={`${c.name}-${c.issuer}`} className="flex items-start gap-2.5">
                  <BadgeCheck aria-hidden className={cn("mt-0.5 size-4 shrink-0", expired ? "text-mute" : "text-success")} />
                  <span className="text-sm">
                    <span className="block font-medium text-fg">{c.name}</span>
                    <span className="block text-xs text-mute">
                      {[c.issuer, c.expires && `${expired ? "Expired" : "Valid to"} ${shortDate(c.expires, true)}`].filter(Boolean).join(" · ")}
                    </span>
                  </span>
                </li>
              );
            })}
          </ul>
        )}

        <dl className="mt-6 grid grid-cols-2 gap-3">
          <div className="rounded-xl bg-surface px-4 py-3">
            <dt className="flex items-center gap-1.5 text-xs text-mute">
              <Award aria-hidden className="size-3.5" />
              Placements
            </dt>
            <dd className="mt-0.5 font-display text-2xl font-bold tabular-nums">{card.placements}</dd>
          </div>
          <div className="rounded-xl bg-surface px-4 py-3">
            <dt className="text-xs text-mute">References</dt>
            <dd className="mt-0.5 font-display text-2xl font-bold tabular-nums">{card.references}</dd>
          </div>
        </dl>

        <div className="mt-6 border-t border-line pt-4 text-xs text-mute">
          <p className="font-medium text-ink-soft">Checked live with Job Rotator: {checkedAt}</p>
          <p className="mt-1">
            If the name does not match the person showing you this card, do not rely on it. Questions?{" "}
            <Link href="/#contact" className="font-medium text-ink underline-offset-4 hover:underline">
              Contact us
            </Link>
            .
          </p>
        </div>
      </div>
    </article>
  );
}

function CardCheck({ ok, children }: { ok: boolean; children: React.ReactNode }) {
  return (
    <li className="flex items-start gap-3">
      {ok ? (
        <CircleCheck aria-hidden className="mt-0.5 size-5 shrink-0 text-success" />
      ) : (
        <CircleAlert aria-hidden className="mt-0.5 size-5 shrink-0 text-danger" />
      )}
      <span className={cn("text-[0.9375rem]", ok ? "text-fg" : "text-danger")}>{children}</span>
    </li>
  );
}

function CardMissing() {
  return (
    <div className="mx-auto w-full max-w-md rounded-[1.25rem] border border-line bg-paper p-8 text-center">
      <span className="mx-auto grid size-12 place-items-center rounded-full bg-surface text-ink">
        <CircleAlert aria-hidden className="size-6" />
      </span>
      <h1 className="mt-4 font-display text-2xl font-bold tracking-[-0.03em]">This card is not valid</h1>
      <p className="mt-2 text-ink-soft">
        The member may have replaced their QR code, or the link was copied wrong. Ask them to open their card again from their
        Job Rotator profile.
      </p>
    </div>
  );
}

