"use client";

import {
  Award,
  BadgeCheck,
  Briefcase,
  CalendarDays,
  CircleAlert,
  CircleCheck,
  Clock,
  Download,
  ExternalLink,
  FileText,
  Link2,
  MapPin,
  Phone,
  QrCode as QrIcon,
  RefreshCw,
} from "lucide-react";
import Link from "next/link";
import { useRef, useState } from "react";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { FileButton } from "@/components/files/FileButton";
import { Button } from "@/components/ui/Button";
import { Modal } from "@/components/ui/dialog";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import type { Category } from "@/data/jobs";
import { cn } from "@/lib/format";
import { remoteEnabled } from "@/lib/platform";
import { SAMPLE_AGREEMENT } from "@/lib/platform/agreement";
import { cardFromMember, cardUrl, isCardToken } from "@/lib/platform/card";
import { shortDate, TIER_LABELS } from "@/lib/platform/format";
import { cardResume, resetCard, useAgreement, useCard, useMyCard, type MemberCardView } from "@/lib/platform/remote";
import { platform, usePlatform } from "@/lib/platform/store";
import { CREDENTIAL_KIND_LABELS, type Agreement, type Member, type ResumeMeta, type SignedAgreement } from "@/lib/platform/types";
import { AgreementText } from "./AgreementText";
import { QrCode, saveQrCode } from "./QrCode";
import { ResumeOnCardSwitch } from "./Resume";
import { Chip, initialsOf, KindChip, Panel, PanelTitle } from "./ui";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";
import { toast } from "@/lib/toast";
import { useSave } from "@/lib/useSave";

/* ---------- the member's own panel ---------- */

type PanelProps = {
  agreement: SignedAgreement;
  phoneVerifiedAt: string | null;
  /** Left out in the demo, which keeps no files. */
  resume?: ResumeMeta | null;
};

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
 * The check marks and the QR card. The card opens a page anyone with the code
 * can see: the member's working profile, without a surname, contact details
 * or anything they told us in private.
 */
function MemberCardPanel({
  agreement,
  phoneVerifiedAt,
  resume,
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
  const { save, busy, error, setError } = useSave();
  const code = useRef<HTMLDivElement>(null);

  async function copyLink() {
    setError("");
    try {
      await navigator.clipboard.writeText(cardUrl(token!));
      toast("The link to your card is copied.");
    } catch {
      setError("We could not copy the link. Open the card and copy its address instead.");
    }
  }

  async function reset() {
    const made = await save(onReset, { done: "Your new QR code is ready. The old one no longer works." });
    if (made) setConfirmReset(false);
  }

  return (
    <Panel>
      <PanelTitle>Your member card</PanelTitle>
      <div className="grid items-start gap-6 md:grid-cols-[13rem_minmax(0,1fr)] md:gap-8 xl:grid-cols-[13rem_minmax(0,1fr)_20rem]">
        <div ref={code} className="mx-auto w-52 rounded-xl border border-line bg-surface/60 p-3 md:mx-0">
          {token ? (
            <QrCode value={cardUrl(token)} label="QR code for your member card" className="w-full rounded-lg" />
          ) : failed ? (
            <FormMessage status="error" message="We could not load your card. Reload the page to try again." />
          ) : (
            <Skeleton className="aspect-square w-full" />
          )}
        </div>

        <div className="flex flex-col gap-4">
          <div className="flex flex-col gap-2 text-ink-soft">
            <p>
              Show this to a company. Scanning it opens your working profile: your skills and experience, about you, your
              certificates, your work record and when you can start.
            </p>
            <p className="text-sm">
              {resume?.onCard
                ? "The card never shows your surname, phone, email, address or private details. Your resume opens from it with everything you wrote in the file."
                : "It never shows your surname, phone, email, address or private details."}
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            {token && (
              <>
                <Button size="sm" variant="outline" href={`/card/${token}`} target="_blank" rel="noopener">
                  <ExternalLink aria-hidden className="size-4" />
                  Open card
                </Button>
                <Button size="sm" variant="outline" onClick={copyLink}>
                  <Link2 aria-hidden className="size-4" />
                  Copy link
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    saveQrCode(code.current?.querySelector("svg"));
                    toast("Your QR code is saved to your downloads.");
                  }}
                >
                  <Download aria-hidden className="size-4" />
                  Save QR code
                </Button>
                {!confirmReset && (
                  <Button size="sm" variant="ghost" onClick={() => setConfirmReset(true)}>
                    <RefreshCw aria-hidden className="size-4" />
                    New code
                  </Button>
                )}
              </>
            )}
          </div>
          {confirmReset && (
            <div className="rounded-xl bg-surface p-4 text-sm">
              <p className="text-ink-soft">Your current QR code will stop working at once. Use this if a photo of it was shared.</p>
              <div className="mt-3 flex gap-2">
                <Button size="sm" onClick={reset} busy={busy}>
                  {busy ? "Making..." : "Make a new code"}
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setConfirmReset(false)} disabled={busy}>
                  Cancel
                </Button>
              </div>
            </div>
          )}
          {error && <FormMessage status="error" message={error} />}
        </div>

        <ul className="grid gap-4 md:col-span-2 md:grid-cols-2 md:border-t md:border-line md:pt-6 xl:col-span-1 xl:grid-cols-1 xl:border-t-0 xl:border-l xl:pt-0 xl:pl-8">
          <CheckRow icon={FileText} title="Member agreement signed" detail={`Version ${agreement.version}, ${shortDate(agreement.signedAt, true)}`}>
            {" · "}
            <button type="button" onClick={() => setReading(true)} className="font-medium text-ink underline-offset-4 hover:underline">
              Read it
            </button>
          </CheckRow>
          {phoneVerifiedAt && <CheckRow icon={Phone} title="Phone number confirmed" detail={`Since ${shortDate(phoneVerifiedAt, true)}`} />}
          {resume !== undefined && (
            <li>
              {resume ? (
                <ResumeOnCardSwitch onCard={resume.onCard} />
              ) : (
                <p className="text-sm text-ink-soft">
                  <span className="block font-medium text-fg">No resume on your card yet</span>
                  Add one under Profile and skills, and it opens from your card.
                </p>
              )}
            </li>
          )}
        </ul>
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
  if (card.data) return <CardView card={card.data} loadResume={() => cardResume(token)} />;
  if (card.error) return <CardMissing />;
  return <Skeleton className="mx-auto h-[30rem] w-full max-w-4xl rounded-[1.25rem]" />;
}

function DemoCard({ token }: { token: string }) {
  const state = usePlatform();
  if (!state) return <Skeleton className="mx-auto h-[30rem] w-full max-w-4xl rounded-[1.25rem]" />;
  const member = platform.memberForCard(token);
  return member ? <CardView card={cardFromMember(member)} /> : <CardMissing />;
}

const STATUS: Record<MemberCardView["status"], string> = {
  available: "Available for work",
  placed: "On a placement now",
  paused: "Not taking offers right now",
  hired: "Hired permanently",
};

const HOURS: Record<MemberCardView["hours"], string> = {
  full: "Full-time",
  part: "Part-time",
  either: "Full-time or part-time",
};

/** "3 days", "5 weeks", "8 months". */
function workedFor(days: number) {
  if (days < 14) return `${days} ${days === 1 ? "day" : "days"}`;
  if (days < 70) return `${Math.round(days / 7)} weeks`;
  return `${Math.round(days / 30)} months`;
}

/** The working profile a scan opens: who they are, what they can do, what they have done and what we checked. */
export function CardView({ card, loadResume }: { card: MemberCardView; loadResume?: () => Promise<Blob> }) {
  const verified = !!card.agreementSignedAt && (card.phoneVerified || !PHONE_CHECK);
  const now = new Date();
  const today = now.toLocaleDateString("en-CA");
  const first = card.name.split(" ")[0];
  const checked = card.credentials.filter((c) => c.verified).length;
  const open = card.status === "available" || card.status === "placed";
  const stats = [
    { icon: Briefcase, label: "Placements", value: card.placements },
    { icon: CalendarDays, label: "Time worked", value: card.daysWorked ? workedFor(card.daysWorked) : "New" },
    { icon: Award, label: "References", value: card.references },
    { icon: BadgeCheck, label: "Certificates", value: card.credentials.length },
  ];

  return (
    <article className="mx-auto w-full max-w-4xl overflow-hidden rounded-[1.25rem] border border-line bg-paper shadow-pop">
      <header className="on-ink bg-[linear-gradient(135deg,var(--color-ink)_0%,var(--color-ink-2)_55%,var(--color-ink-3)_100%)] text-paper">
        <div className="px-6 pt-6 pb-7 sm:px-9 sm:pt-8">
          <p className="flex items-center gap-2 text-sm text-white/75">
            <QrIcon aria-hidden className="size-4" />
            Job Rotator member card
          </p>
          <div className="mt-5 flex items-start gap-4 sm:gap-6">
            <span
              aria-hidden
              className="grid size-16 shrink-0 place-items-center rounded-full bg-accent font-display text-2xl font-bold text-fg sm:size-20 sm:text-3xl"
            >
              {initialsOf(card.name)}
            </span>
            <div className="min-w-0">
              <h1 className="flex items-center gap-2 font-display text-[2rem] leading-none font-bold tracking-[-0.035em] sm:text-[2.6rem]">
                {card.name}
                {verified && <BadgeCheck role="img" aria-label="Verified member" className="size-7 shrink-0 text-[#8fe0b0]" />}
              </h1>
              {card.headline && <p className="mt-2 text-lg leading-snug text-white/90">{card.headline}</p>}
              <ul className="mt-3 flex flex-wrap gap-x-5 gap-y-1.5 text-sm text-white/80">
                <li className="flex items-center gap-1.5">
                  <MapPin aria-hidden className="size-4" />
                  {card.location}
                  {card.anyLocation && ", will travel"}
                </li>
                <li className="flex items-center gap-1.5">
                  <CalendarDays aria-hidden className="size-4" />
                  Member since {shortDate(card.memberSince, true)}
                </li>
              </ul>
            </div>
          </div>
          <p className="mt-5 inline-flex items-center gap-2 rounded-full bg-white/10 px-3.5 py-1.5 text-sm font-medium ring-1 ring-white/20">
            <span aria-hidden className={cn("size-2 rounded-full", card.status === "available" ? "bg-[#8fe0b0]" : "bg-white/50")} />
            {STATUS[card.status]}
          </p>
        </div>
        <dl className="grid grid-cols-2 border-t border-white/15 sm:grid-cols-4">
          {stats.map(({ icon: Icon, label, value }, i) => (
            <div
              key={label}
              className={cn("border-white/15 px-6 py-4 sm:px-7", i === 0 && "sm:pl-9", i % 2 === 1 && "border-l", i > 1 && "border-t sm:border-t-0", i === 2 && "sm:border-l")}
            >
              <dt className="flex items-center gap-1.5 text-xs text-white/75">
                <Icon aria-hidden className="size-3.5" />
                {label}
              </dt>
              <dd className="mt-1 font-display text-2xl font-bold tracking-[-0.03em] tabular-nums">{value}</dd>
            </div>
          ))}
        </dl>
      </header>

      <div className="grid gap-x-10 gap-y-9 px-6 py-8 sm:px-9 lg:grid-cols-[minmax(0,1fr)_17rem]">
        <div className="flex min-w-0 flex-col gap-9">
          {card.about && (
            <CardSection title={`About ${first}`}>
              <p className="leading-relaxed whitespace-pre-line text-ink-soft">{card.about}</p>
            </CardSection>
          )}

          {card.resumeOnCard && loadResume && (
            <section className="flex flex-wrap items-center gap-x-4 gap-y-3 rounded-xl border border-line bg-tint px-4 py-3.5">
              <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-ink text-paper">
                <FileText aria-hidden className="size-4" />
              </span>
              <div className="min-w-0 flex-1 basis-40">
                <h2 className="font-medium text-fg">{first}&apos;s resume</h2>
                <p className="text-sm text-mute">{first} chose to show it on this card</p>
              </div>
              <FileButton
                file={{ title: `${first}'s resume`, load: loadResume }}
                render={(open) => (
                  <Button size="sm" aria-haspopup="dialog" onClick={open}>
                    <FileText aria-hidden className="size-3.5" />
                    View resume
                  </Button>
                )}
              />
            </section>
          )}

          <CardSection title={`What ${first} can do`}>
            <ol className="flex flex-col gap-2">
              {card.skills.map((s, i) => (
                <li key={`${s.title}-${i}`} className="flex items-center gap-3 rounded-xl bg-surface px-4 py-3">
                  <span className={cn("grid size-10 shrink-0 place-items-center rounded-xl", i === 0 ? "bg-ink text-paper" : "bg-paper text-ink")}>
                    <CategoryIcon category={s.field as Category} className="size-4" />
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block font-medium text-fg">{s.title}</span>
                    <span className="block text-sm text-mute">
                      {s.field} · {TIER_LABELS[i] ?? "Skill"}
                    </span>
                  </span>
                  <span className="shrink-0 text-right">
                    {s.years === 0 ? (
                      <span className="text-sm text-ink-soft">Just starting</span>
                    ) : (
                      <>
                        <span className="block font-display text-xl leading-none font-bold tabular-nums">{s.years}</span>
                        <span className="text-xs text-mute">{s.years === 1 ? "year" : "years"}</span>
                      </>
                    )}
                  </span>
                </li>
              ))}
            </ol>
          </CardSection>

          <CardSection title="Work through Job Rotator">
            {card.work.length === 0 ? (
              <p className="text-ink-soft">No placements yet. {first} is new to the rotation.</p>
            ) : (
              <ol className="relative flex flex-col gap-5 border-l-2 border-line pl-6">
                {card.work.map((w) => (
                  <li key={`${w.title}-${w.employer}`} className="relative">
                    <span
                      aria-hidden
                      className={cn("absolute top-1.5 -left-[31px] size-3 rounded-full border-2 border-paper ring-2 ring-line", w.end ? "bg-line-strong" : "bg-ink")}
                    />
                    <p className="font-medium text-fg">{w.title}</p>
                    <p className="text-sm text-ink-soft">
                      {w.employer} ·{" "}
                      {w.start === w.end ? shortDate(w.start, true) : `${shortDate(w.start, true)} to ${w.end ? shortDate(w.end, true) : "now"}`}
                    </p>
                    {(w.stints > 1 || w.reference || w.hired) && (
                      <p className="mt-1.5 flex flex-wrap gap-1.5">
                        {w.hired && <Chip tone="ink">Hired permanently</Chip>}
                        {w.reference && <Chip tone="success">Reference given</Chip>}
                        {w.stints > 1 && <Chip>{w.stints} stints</Chip>}
                      </p>
                    )}
                  </li>
                ))}
              </ol>
            )}
          </CardSection>

          <CardSection title="Education and certificates">
            {card.credentials.length === 0 ? (
              <p className="text-ink-soft">None added yet.</p>
            ) : (
              <ul className="grid gap-2 sm:grid-cols-2">
                {card.credentials.map((c, i) => {
                  const expired = c.expires !== null && c.expires < today;
                  return (
                    <li key={`${c.name}-${i}`} className="flex flex-col gap-2 rounded-xl border border-line px-4 py-3.5">
                      <span>
                        <span className="block font-medium text-fg">{c.name}</span>
                        <span className="block text-sm text-mute">
                          {[CREDENTIAL_KIND_LABELS[c.kind], [c.issuer, c.year].filter(Boolean).join(", ")].filter(Boolean).join(" · ")}
                        </span>
                        {c.expires && (
                          <span className="block text-sm text-mute">
                            {expired ? "Expired" : "Valid to"} {shortDate(c.expires, true)}
                          </span>
                        )}
                      </span>
                      <span className="mt-auto">
                        {expired ? (
                          <Chip tone="danger">Expired</Chip>
                        ) : c.verified ? (
                          <Chip tone="success">
                            <CircleCheck aria-hidden className="size-3" />
                            Checked by us
                          </Chip>
                        ) : (
                          <Chip>Not checked yet</Chip>
                        )}
                      </span>
                    </li>
                  );
                })}
              </ul>
            )}
          </CardSection>
        </div>

        <div className="flex flex-col gap-7">
          {open && (
            <div className="rounded-[1rem] bg-accent-soft p-5">
              <p className="font-display text-lg leading-snug font-bold tracking-[-0.02em]">Want {first} on your team?</p>
              <p className="mt-1.5 text-sm text-ink-soft">
                Post an opening that fits and it is offered in turn to the people in line for it, {first} among them.
              </p>
              <Button href="/register" size="sm" className="mt-4 w-full">
                Post an opening
              </Button>
            </div>
          )}

          <CardSection title="Looking for">
            <p className="flex flex-wrap gap-1.5">
              {card.kinds.map((k) => (
                <KindChip key={k} kind={k} />
              ))}
            </p>
            <ul className="mt-3 flex flex-col gap-2 text-sm text-ink-soft">
              <li className="flex items-center gap-2">
                <Clock aria-hidden className="size-4 shrink-0 text-ink" />
                {HOURS[card.hours]}
              </li>
              {open && (
                <li className="flex items-center gap-2">
                  <CalendarDays aria-hidden className="size-4 shrink-0 text-ink" />
                  {card.availableFrom
                    ? `Can start ${shortDate(card.availableFrom, true)}`
                    : card.status === "placed"
                      ? "Free between placements"
                      : "Can start now"}
                </li>
              )}
              <li className="flex items-center gap-2">
                <MapPin aria-hidden className="size-4 shrink-0 text-ink" />
                {card.anyLocation ? `${card.location} or anywhere in Ontario` : card.location}
              </li>
            </ul>
          </CardSection>

          <CardSection title="What we have checked">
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
              {checked > 0 && (
                <CardCheck ok>
                  {checked} {checked === 1 ? "certificate" : "certificates"} seen and checked by our team
                </CardCheck>
              )}
              {card.resumeOnFile && !card.resumeOnCard && <CardCheck ok>Resume on file, open to companies {first} is in line for</CardCheck>}
            </ul>
          </CardSection>

          <div className="border-t border-line pt-4 text-xs text-mute">
            <p className="font-medium text-ink-soft">
              Read live from Job Rotator: {now.toLocaleString("en-CA", { dateStyle: "medium", timeStyle: "short" })}
            </p>
            <p className="mt-1">
              If the name does not match the person showing you this card, do not rely on it. Questions?{" "}
              <Link href="/#contact" className="font-medium text-ink underline-offset-4 hover:underline">
                Contact us
              </Link>
              .
            </p>
          </div>
        </div>
      </div>
    </article>
  );
}

function CardSection({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section>
      <h2 className="mb-3 font-display text-lg font-bold tracking-[-0.02em]">{title}</h2>
      {children}
    </section>
  );
}

function CardCheck({ ok, children }: { ok: boolean; children: React.ReactNode }) {
  return (
    <li className="flex items-start gap-2.5">
      {ok ? (
        <CircleCheck aria-hidden className="mt-0.5 size-4 shrink-0 text-success" />
      ) : (
        <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0 text-danger" />
      )}
      <span className={cn("text-sm", ok ? "text-ink-soft" : "text-danger")}>{children}</span>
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

