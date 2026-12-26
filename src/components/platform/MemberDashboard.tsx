"use client";

import {
  Award,
  BadgeCheck,
  Banknote,
  BellRing,
  Briefcase,
  CalendarDays,
  CircleCheck,
  CreditCard,
  Clock,
  FileText,
  Hourglass,
  LoaderCircle,
  MapPin,
  PartyPopper,
  Pause,
  PenLine,
  Sparkles,
  Users,
} from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState, type FormEvent, type ReactNode } from "react";
import { Hourglass as HourglassArt } from "@/components/illustrations/Spots";
import { GettingPaid, GettingPaidView } from "@/components/payments/GettingPaid";
import { SignInSettings } from "@/components/auth/SignInSettings";
import { MembershipBilling } from "@/components/payments/MembershipBilling";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import type { Category } from "@/data/jobs";
import { ApiFailure, apiFetch } from "@/lib/apiClient";
import { cn } from "@/lib/format";
import { remoteEnabled } from "@/lib/platform";
import { dateRange, duration, formatPay, ordinal, shortDate, TIER_LABELS, timeLeft, yearsText } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import {
  applied,
  businessDay,
  canApply,
  eligibleButForCredentials,
  inReview,
  matchTier,
  missingCredentials,
  placeInLine,
  standing,
  rotationGroup,
} from "@/lib/platform/rotation";
import {
  issues,
  memberAvailabilitySchema,
  memberBasicsSchema,
  memberCredentialsSchema,
  memberPlanSchema,
  memberSkillsSchema,
} from "@/lib/platform/schemas";
import {
  addCredential,
  applyToRole,
  withdrawApplication,
  deleteCredential,
  editCredential,
  leaveLine,
  leaveWork,
  respondToBuyout,
  respondToOffer,
  setMemberStatus,
  updateMember,
  uploadProof,
  useCheckoutConfig,
  useJobs,
  useMySubscription,
  useMyBuyouts,
  useMyMember,
  useRolesToApply,
  useMyOffers,
  type MemberWork,
  type MyMember,
} from "@/lib/platform/remote";
import { credentialPlan, memberPatchFromInput, payFromApi, toDollars } from "@/lib/platform/remoteViews";
import { currentMember, employerName, platform } from "@/lib/platform/store";
import type { Member, MembershipId, MemberStatus, Opening, PlatformState } from "@/lib/platform/types";
import {
  AvailabilitySection,
  BasicsSection,
  CredentialsSection,
  draftFromMember,
  draftToInput,
  PlanSection,
  SkillsSection,
  type MemberDraft,
} from "./MemberFields";
import {
  DemoFinishJoining,
  RemoteFinishJoining,
} from "./FinishJoining";
import { OpenDoors, RejectedCertificates, type Door } from "./CertificateNotes";
import { LeaveLine } from "./LeaveLine";
import { DemoMemberCardPanel, RemoteMemberCardPanel } from "./MemberCard";
import { ResumePanel } from "./Resume";
import {
  ApplyPanel,
  RotationBanner,
  type ApplyItem,
  type TurnItem,
} from "./RotationNotice";
import {
  DashboardSkeleton,
  PlatformShell,
  RemoteShell,
  SignOutButton,
} from "./PlatformShell";
import {
  Chip,
  DashboardHero,
  EmptyPanel,
  initialsOf,
  type HeroFocus,
  KindChip,
  Panel,
  PanelTitle,
  StatTile,
  revealTabs,
  Tabs,
  useTab,
} from "./ui";
import { PHONE_CHECK, finishedJoining } from "@/lib/platform/phoneCheck";
import { toastError } from "@/lib/toast";
import { errorText, useSave } from "@/lib/useSave";

export function MemberDashboard() {
  // Decided at build time: the API when Clerk is on, the demo store otherwise.
  if (remoteEnabled)
    return (
      <RemoteShell role="member">
        <RemoteMemberDashboard />
      </RemoteShell>
    );
  return (
    <PlatformShell role="member">
      {(state) => <Dashboard state={state} />}
    </PlatformShell>
  );
}

/**
 * Whether a member who has not finished joining chose to look around first.
 * Switching between the steps and the dashboard starts at the top of the page.
 */
function useFinishLater() {
  const [later, set] = useState(false);
  const setLater = (value: boolean) => {
    set(value);
    window.scrollTo({ top: 0 });
  };
  return [later, setLater] as const;
}

/** Demo: everything comes from the browser store. */
function Dashboard({ state }: { state: PlatformState }) {
  const [later, setLater] = useFinishLater();
  const member = currentMember(state);
  if (!member) return null;
  const finished = finishedJoining(member);
  if (!finished && !later)
    return <DemoFinishJoining member={member} onLater={() => setLater(true)} />;

  const open = state.openings.filter((o) => o.status === "open");
  const offers = open.filter((o) => o.queue.some((e) => e.memberId === member.id && e.state === "offered"));
  const inLine = open
    .map((o) => ({ opening: o, place: placeInLine(o, member.id) }))
    .filter((x): x is { opening: Opening; place: number } => x.place !== null && !offers.includes(x.opening))
    .sort((a, b) => a.place - b.place);
  // In line for a rotation role whose company has not accepted them into the group yet.
  const reviewing = open.filter((o) => o.queue.some((e) => e.memberId === member.id && inReview(o, e)));
  // Buyout offers waiting for an answer, and the latest accepted or paid one.
  const myBuyouts = state.buyouts.filter(
    (b) => b.memberId === member.id && (b.status === "offered" || ((b.status === "accepted" || b.status === "paid") && member.status === "hired")),
  );
  // Work under way or booked, and this member's turn in each rotation group.
  const now = new Date();
  const today = businessDay(now);
  const work: MemberWork[] = member.placements.flatMap((p) => {
    const opening = state.openings.find((o) => o.id === p.openingId);
    if (!opening || p.hired || (p.end !== null && p.end < today)) return [];
    return [{ openingId: p.openingId, title: p.title, employer: p.employer, start: p.start, end: p.end, rotation: !!opening.rotation }];
  });
  const turns: TurnItem[] = open.flatMap((o) => {
    const group = rotationGroup(o, now);
    const i = group.findIndex(
      (e) =>
        e.memberId === member.id &&
        (e.state === "waiting" || e.state === "offered"),
    );
    return i < 0 || !o.rotation
      ? []
      : [
          {
            openingId: o.id,
            title: o.title,
            employer: employerName(state, o.employerId),
            turn: i + 1,
            of: group.length,
            stintWeeks: o.rotation.stintWeeks,
            offered: group[i].state === "offered",
          },
        ];
  });
  const roles: ApplyItem[] = open
    .filter((o) => applied(member, o) || canApply(member, o))
    .map((o) => ({
      opening: o,
      employer: employerName(state, o.employerId),
      applied: applied(member, o),
      inLine: o.queue.some((e) => e.memberId === member.id),
      inReview: reviewing.includes(o),
      inLineNow: o.queue.filter((e) => e.state === "waiting" || e.state === "offered").length,
    }));

  // Openings that fit except for a certificate: show which one would open the door.
  const unlock = member.status === "available"
    ? open
        .filter((o) => eligibleButForCredentials(member, o))
        .map((o) => ({ opening: o, missing: missingCredentials(member, o) }))
    : [];

  // The one thing most worth doing next, shown in the header.
  function memberFocus({ jump, setTab }: FocusTools): HeroFocus | null {
    const buyout = state.buyouts.find((b) => b.memberId === member!.id && b.status === "offered");
    if (buyout)
      return {
        label: "Next step",
        icon: PartyPopper,
        title: `${employerName(state, buyout.employerId)} wants to hire you permanently`,
        meta: `$${buyout.amount.toLocaleString("en-CA")} startup money if you say yes`,
        action: { label: "Review the offer", onClick: () => jump("buyout-offer") },
      };
    const soonest = [...offers].sort((a, b) => {
      const by = (o: Opening) => o.queue.find((e) => e.memberId === member!.id)?.respondBy ?? "";
      return by(a).localeCompare(by(b));
    })[0];
    if (soonest) {
      const due = soonest.queue.find((e) => e.memberId === member!.id)?.respondBy;
      return {
        label: "Next step",
        icon: BellRing,
        title: `Answer the ${soonest.title} offer`,
        meta: `${employerName(state, soonest.employerId)}${due ? ` · answer ${timeLeft(due)}` : ""}`,
        action: { label: "Answer now", onClick: () => jump("offers-title") },
      };
    }
    if (inLine[0])
      return {
        label: "Closest to your turn",
        icon: Users,
        title: `You are ${ordinal(inLine[0].place)} in line for ${inLine[0].opening.title}`,
        meta: employerName(state, inLine[0].opening.employerId),
        action: { label: "See your lines", onClick: () => jump("line-title") },
      };
    return skillsFocus(member!, setTab);
  }

  return (
    <MemberView
      member={member}
      offerCount={offers.length}
      lineCount={inLine.length + reviewing.length}
      focus={memberFocus}
      onFinish={finished ? undefined : () => setLater(false)}
      card={finished && <DemoMemberCardPanel member={member} />}
      rotation={
        <RotationBanner
          work={work}
          turns={turns}
          today={today}
          onLeave={async (openingId, { notStarted }) => {
            const left = platform.leaveWork(openingId, member.id, notStarted);
            if (typeof left === "string") throw new Error(left === "already" ? "Your last day here is already today." : "This is not on your list any more.");
            return left;
          }}
        />
      }
      apply={() => (
        <ApplyPanel
          roles={roles}
          onApply={async (id) =>
            platform.applyToRole(id, member.id)
              ? null
              : "You are already in this line, or the role needs something your profile does not show yet."
          }
          onWithdraw={async (id) => {
            platform.withdrawApplication(id, member.id);
            return null;
          }}
        />
      )}
      availability={
        <AvailabilitySwitch
          status={member.status}
          onSet={(status) => platform.setMemberStatus(member.id, status)}
          onReturn={() => platform.setMemberStatus(member.id, "available")}
        />
      }
      buyouts={() => myBuyouts.map((b) => (
        <BuyoutCard
          key={b.id}
          employer={employerName(state, b.employerId)}
          amount={b.amount}
          role={b.role}
          message={b.message}
          money={b.status === "offered" ? "offered" : b.status === "paid" ? "paid" : "waiting"}
          onRespond={(accept) => platform.respondToBuyout(b.id, accept)}
        />
      ))}
      offers={offers.map((o) => (
        <OfferCard key={o.id} opening={o} member={member} state={state} />
      ))}
      lines={[
        ...inLine.map(({ opening }) => (
          <LineRow key={opening.id} opening={opening} member={member} state={state} />
        )),
        ...reviewing.map((opening) => (
          <LineRow key={opening.id} opening={opening} member={member} state={state} />
        )),
      ]}
      unlock={(setTab) => (
        <OpenDoors
          onFix={() => setTab("profile")}
          doors={unlock.map(({ opening: o, missing }) => ({
            id: o.id,
            title: o.title,
            meta: `${employerName(state, o.employerId)} · ${o.location} · ${dateRange(o.start, o.end)}`,
            missing,
            renew: holdsExpired(member.credentials, missing),
          }))}
        />
      )}
      profile={
        <ProfileEditor
          member={member}
          onSave={(input) => {
            const { plan: _plan, ...rest } = input as unknown as Member;
            void _plan;
            platform.updateMember(member.id, rest);
          }}
        />
      }
      membership={<Membership member={member} onSave={(plan) => platform.updateMember(member.id, { plan })} />}
      paid={
        <GettingPaidView
          payouts={null}
          buyouts={myBuyouts
            .filter((b) => b.status !== "offered")
            .map((b) => ({ ...b, employer: employerName(state, b.employerId), fundedAt: null, paidToAccount: false }))}
        />
      }
    />
  );
}

const TABS = ["overview", "profile", "record", "paid", "membership"] as const;
type Tab = (typeof TABS)[number];

type FocusTools = {
  jump: (id: string, toTab?: Tab) => void;
  setTab: (tab: Tab) => void;
};

/** They have one of these already, and it runs out too soon. */
const holdsExpired = (credentials: { name: string }[], missing: string[]) =>
  credentials.some((c) => missing.some((m) => m.toLowerCase() === c.name.toLowerCase()));

/** The fallback nudge when nothing else needs doing. */
function skillsFocus(member: { skills: unknown[] }, setTab: (tab: Tab) => void): HeroFocus | null {
  if (member.skills.length < 3)
    return {
      label: "Open more doors",
      icon: Sparkles,
      title: "Add another skill to join more lines",
      action: { label: "Edit profile", onClick: () => setTab("profile") },
    };
  return null;
}

/** What every member screen shows about the member, from either store. */
type MemberLike = Omit<
  Member,
  "id" | "placements" | "email" | "phone" | "lastPlaced"
> & {
  placements: {
    id: string;
    title: string;
    employer: string;
    start: string;
    end: string | null;
    reference: boolean;
    hired?: boolean;
  }[];
};

/**
 * The member dashboard's layout, whichever store feeds it. The caller
 * renders the offers, lines and buyouts and works out the header focus.
 */
function MemberView({
  member,
  justJoined = false,
  offerCount,
  lineCount,
  focus,
  availability,
  buyouts,
  offers,
  lines,
  unlock,
  profile,
  membership,
  paid,
  onFinish,
  card,
  rotation,
  rejected = [],
  apply,
}: {
  member: MemberLike;
  /** Finished joining a moment ago, so say so. */
  justJoined?: boolean;
  offerCount: number;
  lineCount: number;
  focus: (tools: FocusTools) => HeroFocus | null;
  /** Set while the member has not finished joining: brings back the phone and agreement steps. */
  onFinish?: () => void;
  /** The check marks and QR card, once the member has finished joining. */
  card?: ReactNode;
  /** "You are in rotation": booked stints and turns in rotation groups. */
  rotation?: ReactNode;
  /** Certificates staff could not accept, with their reason. */
  rejected?: { id: string; name: string; reason: string }[];
  /** Roles outside their niche that they can apply to. */
  apply?: (setTab: (tab: Tab) => void) => ReactNode;
  availability: ReactNode;
  buyouts: (setTab: (tab: Tab) => void) => ReactNode[];
  offers: ReactNode[];
  lines: ReactNode[];
  unlock?: (setTab: (tab: Tab) => void) => ReactNode;
  profile: ReactNode;
  membership: ReactNode;
  /** "Getting paid": their bank account and buyout money. */
  paid: ReactNode;
}) {
  const params = useSearchParams();
  // Stripe sends people back with ?payouts= after they connect a bank account.
  const [tab, setTab] = useTab<Tab>(TABS, "overview", params.get("payouts") ? "paid" : null);
  const references = member.placements.filter((p) => p.reference).length;

  /** For the shortcuts outside the tabs themselves. */
  function show(next: Tab) {
    setTab(next);
    revealTabs();
  }

  function jump(id: string, toTab: Tab = "overview") {
    setTab(toTab);
    setTimeout(() => document.getElementById(id)?.scrollIntoView({ behavior: "smooth", block: "start" }), 80);
  }

  return (
    <div className="mt-5">
      {(justJoined || params.get("welcome")) && !onFinish && (
        <div className="mb-6 flex animate-rise items-start gap-3 rounded-[0.875rem] bg-ink p-5 text-paper">
          <PartyPopper aria-hidden className="mt-0.5 size-5 shrink-0 text-paper" />
          <p>
            <strong className="font-semibold">Welcome to Job Rotator, {member.name.split(" ")[0]}.</strong>{" "}
            You are now in line for every opening that matches your skills. We will tell you the moment
            one is yours to accept.
          </p>
        </div>
      )}

      <DashboardHero
        initials={initialsOf(member.name)}
        eyebrow={`${greeting()}, welcome back`}
        title={member.name.split(" ")[0]}
        badge={
          !onFinish && (
            <BadgeCheck
              role="img"
              aria-label="Verified member"
              className="size-[0.8em] shrink-0 text-[#8fe0b0]"
            />
          )
        }
        subtitle={
          onFinish
            ? `You are not in any line yet. ${PHONE_CHECK ? "Confirm your phone and sign" : "Sign"} the member agreement, and you join every line that matches your skills.`
            : member.status === "available"
              ? `You are in line for ${lineCount} ${lineCount === 1 ? "opening" : "openings"}${offerCount ? ` and have ${offerCount} ${offerCount === 1 ? "offer" : "offers"} to answer` : ""}. We tell you the moment one is yours.`
              : member.status === "placed"
                ? "You are on a placement, so you are out of the lines until it ends."
                : member.status === "hired"
                  ? "You were hired permanently. You are out of the lines, and welcome back any time."
                  : "You are paused, so nothing is offered to you until you switch back on."
        }
        actions={<SignOutButton />}
        focus={
          onFinish
            ? {
                label: "Next step",
                icon: PenLine,
                title: "Finish joining to get into line",
                meta: PHONE_CHECK ? "Confirm your phone and sign the member agreement" : "Sign the member agreement",
                action: { label: "Finish joining", onClick: onFinish },
              }
            : focus({ jump, setTab: show })
        }
        stats={[
          { label: "Offers to answer", value: offerCount, hint: offerCount ? "answer soon" : undefined, icon: BellRing },
          { label: "In line for", value: lineCount, hint: lineCount === 1 ? "opening" : "openings", icon: Users },
          { label: "Placements", value: member.placements.length, hint: `${references} ${references === 1 ? "reference" : "references"}`, icon: Award },
        ]}
      >
        {availability}
      </DashboardHero>

      <div className="mt-6">
        <Tabs<Tab>
          label="Profile sections"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: "overview", label: "Overview", count: offerCount || undefined },
            { id: "profile", label: "Profile and skills" },
            { id: "record", label: "My record", count: member.placements.length },
            { id: "paid", label: "Getting paid" },
            { id: "membership", label: "Membership" },
          ]}
        />
      </div>

      <div key={tab} className="content-in mt-6">
        {tab === "overview" && (
          <div className="flex flex-col gap-6">
            <div className="grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
              <div className="flex min-w-0 flex-col gap-6">
                {onFinish && (
                  <div className="flex flex-wrap items-center gap-4 rounded-[0.875rem] border border-ink/15 bg-accent/30 p-5">
                    <span className="grid size-10 shrink-0 place-items-center rounded-full bg-ink text-paper">
                      <PenLine aria-hidden className="size-4" />
                    </span>
                    <p className="min-w-0 flex-1 text-fg">
                      <strong className="font-semibold">
                        You are not offered work yet.
                      </strong>{" "}
                      {PHONE_CHECK
                        ? "Two quick steps put you in line: confirm your phone and sign the member agreement."
                        : "One quick step puts you in line: sign the member agreement."}
                    </p>
                    <Button size="sm" onClick={onFinish}>
                      Finish joining
                    </Button>
                  </div>
                )}
                <RejectedCertificates rejected={rejected} onFix={() => show("profile")} />
                {rotation}
                {buyouts(show)}
                {offers.length > 0 && (
                  <section aria-labelledby="offers-title">
                    <h2
                      id="offers-title"
                      className="mb-3 scroll-mt-24 font-display text-2xl font-bold tracking-[-0.03em]"
                    >
                      {offers.length === 1
                        ? "This one is yours to accept"
                        : "These are yours to accept"}
                    </h2>
                    <div className="flex flex-col gap-3">{offers}</div>
                  </section>
                )}

                {/* The last panel reaches as far down as the profile beside it. */}
                <Panel className="flex flex-col lg:last:flex-1">
                  <PanelTitle id="line-title">Your place in line</PanelTitle>
                  {lines.length === 0 ? (
                    <EmptyPanel
                      icon={Hourglass}
                      art={<HourglassArt className="w-40 sm:w-44" />}
                      title="Nothing in line right now"
                    >
                      {member.status === "available"
                        ? "When an opening matches one of your three skills, you join its line automatically."
                        : "You are not available, so you are not in any lines. Switch to available above when you are ready."}
                    </EmptyPanel>
                  ) : (
                    <ul className="flex flex-col divide-y divide-line">
                      {lines}
                    </ul>
                  )}
                  <p className="mt-auto pt-5 text-sm text-mute">
                    Places are set by skill match, then city, then who has
                    waited longest. In a rotation role, the company chooses who
                    joins its group, then whoever has waited longest goes first,
                    so everyone in it gets a turn. Your plan never changes your
                    place.
                  </p>
                </Panel>
                {apply?.(show)}
                {unlock?.(show)}
              </div>
              <aside
                aria-label="Your profile at a glance"
                className="lg:sticky lg:top-24 lg:self-start"
              >
                <ProfileCard member={member} onEdit={() => show("profile")} />
              </aside>
            </div>
            {card}
            <HowTheLineWorks />
          </div>
        )}
        {tab === "profile" && profile}
        {tab === "record" && <Record member={member} />}
        {tab === "paid" && paid}
        {tab === "membership" && membership}
      </div>
    </div>
  );
}

function initials(name: string) {
  return name
    .split(/\s+/)
    .map((p) => p[0])
    .slice(0, 2)
    .join("")
    .toUpperCase();
}

function ProfileCard({
  member,
  onEdit,
}: {
  member: MemberLike;
  onEdit: () => void;
}) {
  const plan = getMembership(member.plan);
  return (
    <div className="overflow-hidden rounded-[1rem] border border-line bg-paper">
      <div className="on-ink relative bg-ink px-6 pt-6 pb-14 text-paper">
        <p className="text-sm text-white/75">{plan.name} member</p>
        <p className="mt-0.5 flex items-center gap-1.5 font-display text-xl font-bold tracking-[-0.03em]">
          {member.name}
          {finishedJoining(member) && (
            <BadgeCheck
              role="img"
              aria-label="Verified member"
              className="size-5 shrink-0 text-[#8fe0b0]"
            />
          )}
        </p>
        {member.agreement && (
          <p className="mt-1 text-xs text-white/75">
            Agreement signed {shortDate(member.agreement.signedAt, true)}
          </p>
        )}
        {member.headline && (
          <p className="mt-1 text-sm text-white/80">{member.headline}</p>
        )}
      </div>
      <div className="relative px-6 pb-6">
        <span className="absolute -top-9 right-6 grid size-[4.5rem] place-items-center rounded-full border-4 border-paper bg-accent font-display text-2xl font-bold text-fg">
          {initials(member.name)}
        </span>
        <p className="flex items-center gap-1.5 pt-4 text-sm text-ink-soft">
          <MapPin aria-hidden className="size-4" />
          {member.location}
          {member.anyLocation && ", will travel"}
        </p>
        <h3 className="mt-5 text-xs font-semibold tracking-[0.06em] text-mute uppercase">Your three skills</h3>
        <ol className="mt-2.5 flex flex-col gap-2">
          {member.skills.map((sk, i) => (
            <li key={i} className="flex items-center gap-3 rounded-xl bg-surface px-3 py-2.5">
              <span
                className={cn(
                  "grid size-7 shrink-0 place-items-center rounded-full text-xs font-semibold",
                  i === 0 ? "bg-ink text-paper" : "bg-paper text-ink",
                )}
              >
                {i + 1}
              </span>
              <span className="min-w-0">
                <span className="block truncate font-medium text-fg">{sk.title}</span>
                <span className="block text-xs text-mute">
                  {sk.field} · {yearsText(sk.years)}
                </span>
              </span>
            </li>
          ))}
          {member.skills.length < 3 && (
            <li>
              <button
                type="button"
                onClick={onEdit}
                className="flex w-full items-center gap-3 rounded-xl border border-dashed border-line-strong px-3 py-2.5 text-left text-sm font-medium text-ink transition-colors hover:border-ink"
              >
                <span className="grid size-7 place-items-center rounded-full bg-surface">+</span>
                Add a {member.skills.length === 1 ? "second" : "third"} skill to join more lines
              </button>
            </li>
          )}
        </ol>
        <h3 className="mt-5 text-xs font-semibold tracking-[0.06em] text-mute uppercase">Education and certificates</h3>
        {member.credentials.length === 0 ? (
          <p className="mt-2 text-sm text-ink-soft">None added yet.</p>
        ) : (
          <ul className="mt-2.5 flex flex-col gap-2">
            {member.credentials.map((c) => {
              const expired = c.expires !== null && c.expires < new Date().toLocaleDateString("en-CA");
              return (
                <li key={c.id} className="flex items-start gap-2.5">
                  <BadgeCheck
                    aria-hidden
                    className={cn("mt-0.5 size-4 shrink-0", c.verified && !expired ? "text-success" : "text-mute")}
                  />
                  <span className="min-w-0 text-sm">
                    <span className="block font-medium text-fg">{c.name}</span>
                    <span className="block text-xs text-mute">
                      {[
                        [c.issuer, c.year].filter(Boolean).join(", "),
                        expired ? "Expired" : c.verified ? "Checked" : c.rejectedReason ? "Not accepted" : c.proof ? "Waiting for a check" : "Upload proof",
                      ]
                        .filter(Boolean)
                        .join(" · ")}
                    </span>
                  </span>
                </li>
              );
            })}
          </ul>
        )}
        <h3 className="mt-5 text-xs font-semibold tracking-[0.06em] text-mute uppercase">Open to</h3>
        <p className="mt-2 flex flex-wrap gap-1.5">
          {member.kinds.map((k) => (
            <KindChip key={k} kind={k} />
          ))}
        </p>
        <Button variant="outline" className="mt-6 w-full" onClick={onEdit}>
          Edit profile
        </Button>
      </div>
    </div>
  );
}

function HowTheLineWorks() {
  const steps = [
    ["An opening matches a skill", "You join its line in order: skill match, city, then longest wait."],
    ["Your turn comes", "You get the offer and a set time to answer."],
    ["Yes or pass", "Say yes to start, or pass it on with no penalty."],
    ["Hired for good?", "If an employer keeps you, they buy out your contract and that money is paid to you to start your new job."],
  ];
  return (
    <div className="card p-6">
      <h3 className="font-display text-lg font-bold tracking-[-0.02em]">How your line works</h3>
      <ol className="mt-4 grid gap-x-6 gap-y-4 sm:grid-cols-2 xl:grid-cols-4">
        {steps.map(([t, b], i) => (
          <li key={t} className="flex gap-3">
            <span className="grid size-7 shrink-0 place-items-center rounded-full bg-paper font-display text-sm font-bold text-ink">
              {i + 1}
            </span>
            <span>
              <span className="block font-medium text-fg">{t}</span>
              <span className="block text-sm text-ink-soft">{b}</span>
            </span>
          </li>
        ))}
      </ol>
    </div>
  );
}

function greeting() {
  const h = new Date().getHours();
  return h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
}

/**
 * Available or paused, right in the header. Placed and hired members see
 * their state instead, with a way back when the store allows it (`onReturn`).
 */
function AvailabilitySwitch({
  status,
  onSet,
  onReturn,
}: {
  status: MemberStatus;
  onSet: (status: "available" | "paused") => void | Promise<unknown>;
  onReturn?: () => void | Promise<unknown>;
}) {
  const { save, busy, busyWith, error } = useSave();
  const set = (next: "available" | "paused") =>
    save(() => onSet(next), {
      key: next,
      done: next === "available" ? "You are available, and back in line for work that fits." : "You are paused. Nothing is offered to you until you switch back.",
    });
  const comeBack = () => save(() => onReturn?.(), { done: "Thanks. We will line up your next work." });
  if (status === "placed" || status === "hired") {
    return (
      <>
        <span className="inline-flex flex-wrap items-center gap-x-2 gap-y-1 rounded-[1.125rem] bg-white/15 px-3 py-1.5 text-sm font-medium">
          {status === "placed" ? (
            <Briefcase aria-hidden className="size-4" />
          ) : (
            <PartyPopper aria-hidden className="size-4" />
          )}
          {status === "placed" ? "On a placement" : "Hired permanently"}
          {onReturn && (
            <button type="button" disabled={busy} onClick={comeBack} className="ml-1 underline underline-offset-4 hover:text-white disabled:opacity-70">
              {busy ? "Saving..." : status === "hired" ? "I am looking again" : "I am available again"}
            </button>
          )}
          {status === "hired" && !onReturn && (
            <Link href="/#contact" className="ml-1 underline underline-offset-4 hover:text-white">
              Looking again? Tell us
            </Link>
          )}
        </span>
        {error && (
          <div className="mt-3 max-w-md">
            <FormMessage status="error" message={error} tone="dark" />
          </div>
        )}
      </>
    );
  }
  const options = [
    { id: "available", label: "Available", icon: CircleCheck },
    { id: "paused", label: "Paused", icon: Pause },
  ] as const;
  return (
    <>
      <div role="radiogroup" aria-label="Your availability" className="inline-flex rounded-full bg-white/10 p-1 ring-1 ring-white/15">
        {options.map((o) => {
          const on = status === o.id;
          return (
            <button
              key={o.id}
              type="button"
              role="radio"
              aria-checked={on}
              disabled={busy}
              onClick={() => !on && set(o.id)}
              className={cn(
                "inline-flex h-8 items-center gap-1.5 rounded-full px-3.5 text-sm font-medium transition-colors",
                on ? "bg-paper text-ink" : "text-white/80 hover:text-white",
              )}
            >
              {busyWith === o.id ? <LoaderCircle aria-hidden className="size-4 animate-spin" /> : <o.icon aria-hidden className="size-4" />}
              {o.label}
            </button>
          );
        })}
      </div>
      {error && (
        <div className="mt-3 max-w-md">
          <FormMessage status="error" message={error} tone="dark" />
        </div>
      )}
    </>
  );
}

function OfferCard({
  opening,
  member,
  state,
}: {
  opening: Opening;
  member: Member;
  state: PlatformState;
}) {
  const entry = opening.queue.find((e) => e.memberId === member.id)!;
  return (
    <OfferCardView
      title={opening.title}
      employer={employerName(state, opening.employerId)}
      field={opening.field}
      respondBy={entry.respondBy}
      tier={entry.tier}
      when={dateRange(opening.start, opening.end)}
      howLong={duration(opening.start, opening.end)}
      where={`${opening.location}, ${opening.workplace.toLowerCase()}`}
      pay={formatPay(opening.pay)}
      summary={opening.summary}
      coverReason={opening.coverReason}
      requiredCredentials={opening.requiredCredentials}
      requirements={opening.requirements}
      onRespond={(accept) => platform.respondToOffer(opening.id, member.id, accept)}
    />
  );
}

/**
 * An offer to answer, whichever store it came from. Details the store does
 * not know (field, tier, summary) are simply left out.
 */
function OfferCardView({
  title,
  employer,
  field,
  respondBy,
  tier,
  when,
  howLong,
  where,
  pay,
  summary,
  coverReason,
  requiredCredentials,
  requirements,
  onRespond,
}: {
  title: string;
  employer: string;
  field?: Category;
  respondBy: string | null;
  tier?: number;
  when: string;
  howLong: string;
  where: string;
  pay: string;
  summary?: string;
  coverReason?: string | null;
  requiredCredentials: string[];
  requirements: string[];
  onRespond: (accept: boolean) => void | Promise<unknown>;
}) {
  const [confirmPass, setConfirmPass] = useState(false);
  const { save, busy, busyWith, error } = useSave();
  const respond = (accept: boolean) =>
    save(() => onRespond(accept), {
      key: accept ? "yes" : "pass",
      done: accept ? `${title} is yours. ${employer} has been told.` : "Passed on to the next person. You keep your place everywhere else.",
      loud: true,
    });

  return (
    <article className="overflow-hidden rounded-[1rem] border-2 border-accent bg-paper">
      <div className="flex flex-wrap items-center justify-between gap-2 bg-accent-soft px-5 py-3 sm:px-6">
        <p className="flex items-center gap-2 font-medium text-fg">
          <Clock aria-hidden className="size-4 text-accent-deep" />
          Answer {respondBy ? timeLeft(respondBy) : "soon"}
        </p>
        {tier !== undefined && TIER_LABELS[tier] && (
          <Chip tone="ink">
            Matched on your {TIER_LABELS[tier].toLowerCase()}
          </Chip>
        )}
      </div>
      <div className="p-5 sm:p-6">
        <div className="flex items-start gap-4">
          <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-ink text-paper">
            {field ? (
              <CategoryIcon category={field} className="size-5" />
            ) : (
              <Briefcase aria-hidden className="size-5" />
            )}
          </span>
          <div className="min-w-0">
            <h3 className="font-display text-2xl leading-tight font-bold tracking-[-0.03em]">{title}</h3>
            <p className="mt-1 text-ink-soft">{employer}</p>
          </div>
        </div>
        <dl className="mt-5 grid grid-cols-2 gap-3 sm:grid-cols-4">
          <Fact icon={CalendarDays} label="When" value={when} />
          <Fact icon={Hourglass} label="How long" value={howLong} />
          <Fact icon={MapPin} label="Where" value={where} />
          <Fact icon={Sparkles} label="Pay" value={pay} />
        </dl>
        {summary && (
          <p className="mt-5 leading-relaxed text-ink-soft">{summary}</p>
        )}
        {coverReason && (
          <p className="mt-3 text-sm text-ink-soft">
            <strong className="font-medium text-fg">Cover for:</strong>{" "}
            {coverReason.toLowerCase()}. The regular person keeps their job and
            returns when this ends.
          </p>
        )}
        {requiredCredentials.length > 0 && (
          <p className="mt-4 flex flex-wrap items-center gap-2 text-sm text-ink-soft">
            <span className="font-medium text-fg">Required:</span>
            {requiredCredentials.map((c) => (
              <Chip key={c} tone="success">
                <BadgeCheck aria-hidden className="size-3.5" />
                {c}, you hold it
              </Chip>
            ))}
          </p>
        )}
        {requirements.length > 0 && (
          <ul className="mt-4 flex flex-wrap gap-2">
            {requirements.map((r) => (
              <li key={r}>
                <Chip>{r}</Chip>
              </li>
            ))}
          </ul>
        )}
        <div className="mt-6 flex flex-col gap-2 sm:flex-row">
          <Button size="lg" busy={busyWith === "yes"} disabled={busy} onClick={() => respond(true)}>
            <CircleCheck aria-hidden className="size-4" />
            {busyWith === "yes" ? "Booking it..." : "Yes, I will take it"}
          </Button>
          {confirmPass ? (
            <div className="flex flex-col gap-2 rounded-xl bg-surface p-3 sm:flex-row sm:items-center">
              <p className="text-sm text-fg">Pass this to the next person in line?</p>
              <div className="flex gap-2">
                <Button size="sm" variant="primary" busy={busyWith === "pass"} disabled={busy} onClick={() => respond(false)}>
                  Yes, pass
                </Button>
                <Button size="sm" variant="ghost" disabled={busy} onClick={() => setConfirmPass(false)}>
                  Keep it
                </Button>
              </div>
            </div>
          ) : (
            <Button size="lg" variant="outline" disabled={busy} onClick={() => setConfirmPass(true)}>
              Not this time
            </Button>
          )}
        </div>
        {error && (
          <div className="mt-3">
            <FormMessage status="error" message={error} />
          </div>
        )}
        <p className="mt-3 text-sm text-mute">
          Passing never counts against you. You keep your place for everything else.
        </p>
      </div>
    </article>
  );
}

function Fact({
  icon: Icon,
  label,
  value,
}: {
  icon: typeof Clock;
  label: string;
  value: string;
}) {
  return (
    <div className="rounded-xl bg-surface px-3.5 py-3">
      <dt className="flex items-center gap-1.5 text-xs text-mute">
        <Icon aria-hidden className="size-3.5" />
        {label}
      </dt>
      <dd className="mt-0.5 font-medium text-fg">{value}</dd>
    </div>
  );
}

function LineRow({
  opening,
  member,
  state,
}: {
  opening: Opening;
  member: Member;
  state: PlatformState;
}) {
  const tier = matchTier(member, opening) ?? 0;
  const at = standing(opening, member.id);
  if (!at) return null;
  return (
    <LineRowView
      {...at}
      title={opening.title}
      meta={`${employerName(state, opening.employerId)} · ${opening.location} · ${dateRange(opening.start, opening.end)}`}
      chips={
        <>
          <KindChip kind={opening.kind} />
          <Chip>{TIER_LABELS[tier]}</Chip>
          <Chip>{formatPay(opening.pay)}</Chip>
        </>
      }
    />
  );
}

function LineRowView({
  place,
  of,
  inReview,
  title,
  meta,
  chips,
  leave,
}: {
  place: number;
  /** How many people the place is out of. */
  of: number;
  /** The company has not accepted them into its rotation group yet. */
  inReview: boolean;
  title: string;
  meta: string;
  chips?: ReactNode;
  /** The way out of this line. */
  leave?: ReactNode;
}) {
  const ahead = place - 1;
  return (
    <li className="flex flex-wrap items-center gap-4 py-4 first:pt-0 last:pb-0">
      <p
        className={cn(
          "flex w-[5.25rem] shrink-0 flex-col items-center rounded-xl py-3",
          ahead === 0 && !inReview ? "bg-ink text-paper" : "bg-surface text-fg",
        )}
      >
        <span className="font-display text-2xl leading-none font-bold tabular-nums">{ordinal(place)}</span>
        <span className={cn("mt-1.5 text-xs leading-none tabular-nums", ahead === 0 && !inReview ? "text-paper/80" : "text-ink-soft")}>of {of} in line</span>
      </p>
      <div className="min-w-0 flex-1">
        <p className="flex flex-wrap items-center gap-x-2 gap-y-1 font-medium text-fg">
          {title}
          {inReview && (
            <Chip tone="accent">
              <Hourglass aria-hidden className="size-3" />
              With the company
            </Chip>
          )}
        </p>
        <p className="mt-0.5 text-sm text-ink-soft">{meta}</p>
        {chips && <p className="mt-1.5 flex flex-wrap gap-1.5">{chips}</p>}
      </div>
      <div className="w-full text-sm text-ink-soft sm:w-auto sm:max-w-[14rem] sm:text-right">
        {inReview
          ? "The company is choosing its rotation group."
          : ahead === 0 ? "You are next." : `${ahead} ${ahead === 1 ? "person" : "people"} ahead of you`}
        {leave && <div className="mt-1.5">{leave}</div>}
      </div>
    </li>
  );
}

type ProfileInput = ReturnType<typeof draftToInput>;

/**
 * The profile form. `onSave` gets the checked input and the proof files
 * picked in this edit (keyed by credential id). It may return a promise: a
 * refusal shows its message (and field errors), and when it resolves to the
 * saved profile the form starts again from it.
 */
function ProfileEditor({
  member,
  onSave,
  api = false,
}: {
  member: Omit<Member, "placements">;
  onSave: (input: ProfileInput, draft: MemberDraft, files: Map<string, File>) => void | Promise<Omit<Member, "placements"> | void>;
  /** On the API: the email is the sign-in's and a phone number is required. */
  api?: boolean;
}) {
  const [draft, setDraft] = useState<MemberDraft>(() => draftFromMember(member));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState(false);
  const { save: send, busy, error: failure, setError: setFailure } = useSave();
  const [files] = useState(() => new Map<string, File>());
  const props = {
    value: draft,
    onChange: (p: Partial<MemberDraft>) => {
      setSaved(false);
      setDraft((d) => ({ ...d, ...p }));
    },
    errors,
    onProofFile: (id: string, file: File | null) => {
      if (file) files.set(id, file);
      else files.delete(id);
    },
  };

  async function save(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    const input = draftToInput(draft);
    const found: Record<string, string> = {};
    for (const schema of [memberBasicsSchema, memberSkillsSchema, memberCredentialsSchema, memberAvailabilitySchema]) {
      const r = schema.safeParse(input);
      if (!r.success) Object.assign(found, issues(r.error));
    }
    setErrors(found);
    if (Object.keys(found).length) {
      const first = Object.keys(found)[0];
      document.querySelector<HTMLElement>(`[data-field="${first}"] input, [data-field="${first}"] select, [data-field="${first}"] button`)?.focus();
      setFailure("");
      toastError(`Not saved yet. ${found[first]}`);
      return;
    }
    // The save bar follows them down the page, but the message above it may not be in sight.
    const worked = await send(
      async () => {
        try {
          const fresh = await onSave(input, draft, files);
          if (!fresh) return;
          files.clear();
          setDraft(draftFromMember(fresh));
        } catch (err) {
          // The API's field names are not always this form's, so say what is wrong as well as marking it.
          const wrong = err instanceof ApiFailure ? err.errors : undefined;
          if (!wrong) throw err;
          setErrors(wrong);
          throw new Error(Object.values(wrong)[0]);
        }
      },
      { done: "Profile saved. Your lines are updated.", loud: true },
    );
    setSaved(worked);
  }

  return (
    <form noValidate onSubmit={save} className="flex flex-col gap-4">
      <Panel>
        <PanelTitle>About you</PanelTitle>
        <BasicsSection
          {...props}
          lockEmail={api}
          phoneRequired={api}
          phoneHint={`${PHONE_CHECK ? "A new number has to be confirmed by text before your next offer. " : ""}Companies see it only after you say yes.`}
        />
      </Panel>
      <Panel>
        <PanelTitle>Your three skills</PanelTitle>
        <SkillsSection {...props} />
      </Panel>
      <Panel>
        <PanelTitle>Education and certificates</PanelTitle>
        <CredentialsSection {...props} />
      </Panel>
      <Panel>
        <PanelTitle>When you can work</PanelTitle>
        <AvailabilitySection {...props} />
      </Panel>
      {failure && <FormMessage status="error" message={failure} />}
      <div className="sticky bottom-4 z-10 flex items-center justify-end gap-3 rounded-full border border-line bg-paper/95 p-2 pl-5 shadow-pop backdrop-blur">
        <p role="status" className="mr-auto text-sm text-ink-soft">
          {busy ? "Saving your profile..." : saved ? "Saved. Your lines are updated." : "Changes update your place in every line."}
        </p>
        <Button type="submit" busy={busy}>
          {busy ? "Saving..." : "Save profile"}
        </Button>
      </div>
    </form>
  );
}

function Record({ member }: { member: MemberLike }) {
  const months = member.placements.reduce((sum, p) => {
    if (!p.end) return sum;
    return (
      sum +
      Math.max(0, (Date.parse(p.end) - Date.parse(p.start)) / (30 * 86_400_000))
    );
  }, 0);
  return (
    <div className="flex flex-col gap-6">
      <div className="grid gap-3 sm:grid-cols-3">
        <StatTile tone="ink" icon={Briefcase} label="Placements" value={member.placements.length} />
        <StatTile icon={CalendarDays} label="Experience gained" value={`${Math.round(months * 10) / 10} mo`} hint="From finished placements" />
        <StatTile icon={Award} label="References" value={member.placements.filter((p) => p.reference).length} />
      </div>
      <Panel>
        <PanelTitle>Every placement</PanelTitle>
        {member.placements.length === 0 ? (
          <EmptyPanel icon={Briefcase} title="Your first placement will show here">
            Two months here, two months there: it adds up to real experience and references.
          </EmptyPanel>
        ) : (
          <ol className="relative flex flex-col gap-5 border-l-2 border-line pl-6">
            {[...member.placements].reverse().map((p) => (
              <li key={p.id} className="relative">
                <span aria-hidden className="absolute top-1.5 -left-[31px] size-3 rounded-full border-2 border-paper bg-ink ring-2 ring-line" />
                <p className="font-medium text-fg">{p.title}</p>
                <p className="text-sm text-ink-soft">
                  {p.employer} ·{" "}
                  {p.start === p.end
                    ? shortDate(p.start, true)
                    : `${shortDate(p.start, true)} to ${p.end ? shortDate(p.end, true) : "now"}`}
                </p>
                <p className="mt-1.5">
                  {p.hired && (
                    <Chip tone="ink" className="mr-1.5">
                      Hired permanently
                    </Chip>
                  )}
                  {p.reference ? (
                    <Chip tone="success">Reference given</Chip>
                  ) : (
                    <Chip>Reference pending</Chip>
                  )}
                </p>
              </li>
            ))}
          </ol>
        )}
      </Panel>
    </div>
  );
}

function Membership({
  member,
  onSave,
  billing,
  unpaid,
  switchNote,
}: {
  member: Omit<Member, "placements">;
  onSave: (plan: MembershipId) => void | Promise<unknown>;
  /** Paying, receipts and cancelling. Left out in the demo, which takes no payment. */
  billing?: ReactNode;
  /** On this plan, but the monthly payment has not started. */
  unpaid?: boolean;
  /** What switching to this plan does to a monthly payment that is already running. */
  switchNote?: (plan: MembershipId) => string | null;
}) {
  const [draft, setDraft] = useState<MemberDraft>(() => draftFromMember(member));
  const { save, busy, error: failure } = useSave();
  const plan = getMembership(member.plan);
  const next = getMembership(draft.plan);
  const same = draft.plan === member.plan;
  const note = same ? null : switchNote?.(draft.plan);
  return (
    <div className="flex flex-col gap-4">
      <div className="on-ink flex flex-col gap-1 rounded-[1rem] bg-ink p-6 text-paper sm:p-7">
        <p className="flex items-center gap-2.5 text-white/75">
          Your plan
          <span className="inline-flex items-center gap-1.5 rounded-full bg-white/15 px-2.5 py-0.5 text-sm font-medium text-paper">
            {!unpaid && <CircleCheck aria-hidden className="size-3.5 text-[#8fe0b0]" />}
            {unpaid ? "Not paid yet" : "Active"}
          </span>
        </p>
        <p className="font-display text-3xl font-bold tracking-[-0.04em]">
          {plan.name} · {plan.price === 0 ? "Free" : `$${plan.price}/month`}
        </p>
        <p className="text-white/80">Member since {shortDate(member.joined, true)}</p>
      </div>
      {billing}
      <Panel>
        <PanelTitle>Change plan</PanelTitle>
        <PlanSection
          value={draft}
          errors={{}}
          current={member.plan}
          currentLabel={unpaid ? "Your plan" : "Active"}
          onChange={(p) => setDraft((d) => ({ ...d, ...p }))}
        />
        <div className="mt-6 flex flex-wrap items-center justify-end gap-3">
          {same ? (
            <p className="text-sm text-ink-soft">{plan.name} is your plan now. Pick another to switch.</p>
          ) : (
            <Button
              busy={busy}
              onClick={() => {
                if (memberPlanSchema.safeParse(draft).success) void save(() => onSave(draft.plan), { done: `You are on the ${next.name} plan now.` });
              }}
            >
              {busy ? "Switching..." : `Switch to ${next.name}`}
            </Button>
          )}
        </div>
        {failure && (
          <div className="mt-4">
            <FormMessage status="error" message={failure} />
          </div>
        )}
        {note && <p className="mt-4 text-sm text-ink-soft">{note}</p>}
        <p className="mt-4 text-sm text-mute">
          {!billing && "This is a demo, so no payment is taken. "}
          <Link href="/#contact" className="underline underline-offset-4">
            Questions? Contact us.
          </Link>
        </p>
      </Panel>
    </div>
  );
}

/** A buyout offer to answer, or the news that it was accepted. `amount` is in dollars. */
function BuyoutCard({
  employer,
  amount: dollars,
  role,
  message,
  money,
  onRespond,
  onGettingPaid,
}: {
  employer: string;
  amount: number;
  role: string;
  message: string;
  /** Waiting for their answer, then for the company to pay it in, then theirs to send to their bank, then paid. */
  money: "offered" | "waiting" | "ready" | "paid";
  onRespond: (accept: boolean) => void | Promise<unknown>;
  /** Goes to where they send it to their bank. */
  onGettingPaid?: () => void;
}) {
  const { save, busy, busyWith, error } = useSave();
  const amount = `$${dollars.toLocaleString("en-CA")}`;

  const respond = (accept: boolean) =>
    save(() => onRespond(accept), {
      key: accept ? "yes" : "no",
      done: accept ? `Congratulations. ${employer} has been told you said yes.` : "You stay in the rotation, with your place in every line.",
      loud: true,
    });

  if (money !== "offered") {
    return (
      <div className="on-ink flex items-start gap-4 rounded-[1rem] bg-ink p-6 text-paper">
        <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-white/15">
          <PartyPopper aria-hidden className="size-5" />
        </span>
        <div>
          <p className="font-display text-xl font-bold tracking-[-0.03em]">
            You were hired permanently by {employer}.
          </p>
          <p className="mt-1 text-white/80">
            {money === "paid"
              ? `Your ${amount} startup money has been paid to you. Go and get set for your new job.`
              : money === "ready"
                ? `Your ${amount} startup money has arrived, for your outfit, travel and lunches in your first weeks.`
                : `Your ${amount} startup money comes to you once they pay it in, for your outfit, travel and lunches in your first weeks.`}
          </p>
          {money !== "paid" && onGettingPaid && (
            <Button size="sm" variant="light" className="mt-4" onClick={onGettingPaid}>
              <Banknote aria-hidden className="size-4" />
              {money === "ready" ? "Send it to my bank" : "Set up getting paid"}
            </Button>
          )}
        </div>
      </div>
    );
  }
  return (
    <article id="buyout-offer" className="scroll-mt-24 overflow-hidden rounded-[1rem] border-2 border-ink bg-paper">
      <div className="on-ink flex flex-wrap items-center justify-between gap-2 bg-ink px-5 py-3 text-paper sm:px-6">
        <p className="flex items-center gap-2 font-medium">
          <PartyPopper aria-hidden className="size-4" />
          A permanent job offer
        </p>
        <span className="text-sm text-white/75">Contract buyout</span>
      </div>
      <div className="p-5 sm:p-6">
        <h3 className="font-display text-2xl leading-tight font-bold tracking-[-0.03em]">
          {employer} wants to hire you permanently
        </h3>
        <p className="mt-1 text-ink-soft">As {role}</p>
        {message && (
          <p className="mt-4 rounded-xl bg-surface px-4 py-3 text-fg">
            &ldquo;{message}&rdquo;
          </p>
        )}
        <div className="mt-5 flex flex-wrap items-center gap-4 rounded-xl border border-line p-4">
          <span className="font-display text-3xl font-bold tracking-[-0.04em] text-ink tabular-nums">{amount}</span>
          <span className="max-w-sm text-sm text-ink-soft">
            They buy out your contract with Job Rotator, and every dollar is paid to you as startup money for your
            new job.
          </span>
        </div>
        <div className="mt-6 flex flex-col gap-2 sm:flex-row">
          <Button size="lg" busy={busyWith === "yes"} disabled={busy} onClick={() => respond(true)}>
            <CircleCheck aria-hidden className="size-4" />
            {busyWith === "yes" ? "Accepting..." : "Accept the permanent job"}
          </Button>
          <Button size="lg" variant="outline" busy={busyWith === "no"} disabled={busy} onClick={() => respond(false)}>
            Stay in the rotation
          </Button>
        </div>
        {error && (
          <div className="mt-3">
            <FormMessage status="error" message={error} />
          </div>
        )}
        <p className="mt-3 text-sm text-mute">Saying no keeps your place in every line.</p>
      </div>
    </article>
  );
}

/* ---------- on the API ---------- */

/** The " (required)" the job board adds to required certificates. */
const REQUIRED = " (required)";

/**
 * API: the signed-in member's profile, lines, offers and buyouts. An offer
 * says what the opening is; the job board listing (for posted openings)
 * fills in the field, workplace and summary when it is there.
 */
function RemoteMemberDashboard() {
  const [later, setLater] = useFinishLater();
  // Signed just now, on this page. Coming back from Stripe loses the ?welcome=1 they arrived with.
  const [justJoined, setJustJoined] = useState(false);
  const mine = useMyMember();
  const offers = useMyOffers();
  const buyouts = useMyBuyouts();
  const jobs = useJobs();
  const roles = useRolesToApply();
  const billing = useMySubscription();
  const checkout = useCheckoutConfig().data;
  const failed = mine.error ?? offers.error ?? buyouts.error;

  if (!mine.data) {
    return failed ? (
      <div className="mt-8">
        <FormMessage status="error" message={errorText(failed)} />
      </div>
    ) : (
      <DashboardSkeleton role="member" />
    );
  }

  const { member, lines, work = [] } = mine.data;
  const finished = finishedJoining(member);
  if (!finished && !later)
    return (
      <RemoteFinishJoining
        member={member}
        onLater={() => setLater(true)}
        onSigned={() => {
          setJustJoined(true);
          window.scrollTo({ top: 0 });
        }}
      />
    );
  const myOffers = offers.data ?? [];
  const allBuyouts = buyouts.data ?? [];
  const jobById = new Map((jobs.data ?? []).map((j) => [j.id, j]));
  // Lines come nearest first; offers show on their own.
  const inLine = lines.filter((l) => l.state === "waiting" && !l.inReview);
  const reviewing = lines.filter((l) => l.inReview);
  const shownBuyouts = allBuyouts.filter(
    (b) => b.status === "offered" || ((b.status === "accepted" || b.status === "paid") && member.status === "hired"),
  );
  const tierFor = (category: Category | undefined) => {
    const i = category ? member.skills.findIndex((s) => s.field === category) : -1;
    return i >= 0 ? i : undefined;
  };

  // Roles that fit except for a certificate. The board does not give start dates, so this looks at what is valid today.
  const today = businessDay(new Date());
  const taken = new Set([...lines.map((l) => l.openingId), ...work.map((w) => w.openingId)]);
  const doors: Door[] =
    finished && member.status === "available"
      ? (jobs.data ?? []).flatMap((job) => {
          const requiredCredentials = job.requirements.filter((r) => r.endsWith(REQUIRED)).map((r) => r.slice(0, -REQUIRED.length));
          const inReach = job.workplace === "Remote" || job.location === member.location || member.anyLocation;
          if (!requiredCredentials.length || !inReach || tierFor(job.category) === undefined || taken.has(job.id)) return [];
          const missing = missingCredentials(member, { requiredCredentials, start: today });
          return missing.length ? [{ id: job.id, title: job.title, meta: `${job.company} · ${job.location}`, missing, renew: holdsExpired(member.credentials, missing) }] : [];
        })
      : [];

  function focus({ jump, setTab }: FocusTools): HeroFocus | null {
    const buyout = allBuyouts.find((b) => b.status === "offered");
    if (buyout)
      return {
        label: "Next step",
        icon: PartyPopper,
        title: `${buyout.employerName} wants to hire you permanently`,
        meta: `$${toDollars(buyout.amount).toLocaleString("en-CA")} startup money if you say yes`,
        action: { label: "Review the offer", onClick: () => jump("buyout-offer") },
      };
    // The API sends offers soonest deadline first.
    const soonest = myOffers[0];
    if (soonest)
      return {
        label: "Next step",
        icon: BellRing,
        title: `Answer the ${soonest.title} offer`,
        meta: `${soonest.employer} · answer ${timeLeft(soonest.respondBy)}`,
        action: { label: "Answer now", onClick: () => jump("offers-title") },
      };
    const arrived = allBuyouts.find((b) => b.status === "accepted" && b.fundedAt);
    if (arrived)
      return {
        label: "Next step",
        icon: Banknote,
        title: `Your $${toDollars(arrived.amount).toLocaleString("en-CA")} from ${arrived.employerName} has arrived`,
        meta: "Send it to your bank account under Getting paid.",
        action: { label: "Open Getting paid", onClick: () => setTab("paid") },
      };
    const price = getMembership(member.plan).price;
    if (checkout?.enabled && price > 0 && billing.data && !billing.data.subscription?.live)
      return {
        label: "Next step",
        icon: CreditCard,
        title: "Pay for your membership",
        meta: `$${price} a month by card. It never changes your place in line.`,
        action: { label: "Go to payment", onClick: () => setTab("membership") },
      };
    if (reviewing[0] && !member.resume)
      return {
        label: "Next step",
        icon: FileText,
        title: "Add your resume",
        meta: `${reviewing[0].employer} is choosing who joins its ${reviewing[0].title} group`,
        action: { label: "Add it now", onClick: () => jump("resume-title", "profile") },
      };
    if (inLine[0])
      return {
        label: "Closest to your turn",
        icon: Users,
        title: `You are ${ordinal(inLine[0].place)} in line for ${inLine[0].title}`,
        meta: inLine[0].employer,
        action: { label: "See your lines", onClick: () => jump("line-title") },
      };
    return skillsFocus(member, setTab);
  }

  async function saveProfile(input: ProfileInput, draft: MemberDraft, files: Map<string, File>) {
    await updateMember(memberPatchFromInput(input as Parameters<typeof memberPatchFromInput>[0]));
    const plan = credentialPlan(member.credentials, draft.credentials, files);
    for (const id of plan.remove) await deleteCredential(id);
    for (const { body, file } of plan.add) {
      const added = await addCredential(body);
      if (file) await uploadProof(added.credential.id, file);
    }
    for (const { id, body } of plan.edit) await editCredential(id, body);
    for (const { id, file } of plan.upload) await uploadProof(id, file);
    // Start the form again from what the API saved, so new credentials carry their real ids.
    return (await apiFetch<MyMember>("/v1/me/member")).member;
  }

  return (
    <>
      {failed && (
        <div className="mt-5">
          <FormMessage status="error" message={errorText(failed)} />
        </div>
      )}
      <MemberView
        member={member}
        justJoined={justJoined}
        offerCount={myOffers.length}
        lineCount={inLine.length + reviewing.length}
        focus={focus}
        onFinish={finished ? undefined : () => setLater(false)}
        card={
          finished && (
            <RemoteMemberCardPanel
              agreement={member.agreement!}
              phoneVerifiedAt={member.phoneVerifiedAt}
              resume={member.resume ?? null}
            />
          )
        }
        availability={
          <AvailabilitySwitch
            status={member.status}
            onSet={(status) => setMemberStatus(status)}
            // The API lets a placed member say the placement is over; coming back from hired is for an admin.
            onReturn={member.status === "placed" ? () => setMemberStatus("available") : undefined}
          />
        }
        buyouts={(setTab) =>
          shownBuyouts.map((b) => (
            <BuyoutCard
              key={b.id}
              employer={b.employerName}
              amount={toDollars(b.amount)}
              role={b.role}
              message={b.message}
              money={b.status === "offered" ? "offered" : b.status === "paid" ? "paid" : b.fundedAt ? "ready" : "waiting"}
              onRespond={(accept) => respondToBuyout(b.id, accept)}
              onGettingPaid={() => setTab("paid")}
            />
          ))
        }
        offers={myOffers.map((o) => {
          const job = jobById.get(o.openingId);
          const required = job?.requirements.filter((r) => r.endsWith(REQUIRED)) ?? [];
          return (
            <OfferCardView
              key={o.openingId}
              title={o.title}
              employer={o.employer}
              field={job?.category}
              respondBy={o.respondBy}
              tier={tierFor(job?.category)}
              when={dateRange(o.start, o.end)}
              howLong={duration(o.start, o.end)}
              where={job ? `${o.location}, ${job.workplace.toLowerCase()}` : o.location}
              pay={formatPay(payFromApi(o.pay))}
              summary={job?.summary}
              requiredCredentials={required.map((r) => r.slice(0, -REQUIRED.length))}
              requirements={job?.requirements.filter((r) => !r.endsWith(REQUIRED)) ?? []}
              onRespond={(accept) => respondToOffer(o.openingId, accept)}
            />
          );
        })}
        lines={[...inLine, ...reviewing].map((l) => {
          const job = jobById.get(l.openingId);
          const tier = tierFor(job?.category);
          return (
            <LineRowView
              key={l.openingId}
              place={l.place}
              of={l.of}
              inReview={l.inReview}
              title={l.title}
              meta={job ? `${l.employer} · ${job.location}` : l.employer}
              leave={<LeaveLine title={l.title} employer={l.employer} onLeave={() => leaveLine(l.openingId)} />}
              chips={
                job && (
                  <>
                    {tier !== undefined && <Chip>{TIER_LABELS[tier]}</Chip>}
                    {job.salary && (
                      <Chip>
                        {formatPay(
                          payFromApi({
                            amount: job.salary.minCents,
                            period: job.salary.period,
                          }),
                        )}
                      </Chip>
                    )}
                  </>
                )
              }
            />
          );
        })}
        rotation={
          <RotationBanner
            work={work}
            turns={lines.flatMap((l) =>
              l.turn ? [{ openingId: l.openingId, title: l.title, employer: l.employer, ...l.turn, offered: l.state === "offered" }] : [],
            )}
            today={today}
            onLeave={(openingId, input) => leaveWork(openingId, input)}
          />
        }
        rejected={member.credentials.flatMap((c) => (c.rejectedReason ? [{ id: c.id, name: c.name, reason: c.rejectedReason }] : []))}
        unlock={(setTab) => <OpenDoors doors={doors} onFix={() => setTab("profile")} />}
        apply={(setTab) => (
          <ApplyPanel
            onAddResume={member.resume ? undefined : () => setTab("profile")}
            roles={(roles.data ?? []).map((r) => ({
              ...r,
              opening: { ...r.opening, pay: payFromApi(r.opening.pay) },
            }))}
            onApply={(id) => attempt(() => applyToRole(id))}
            onWithdraw={(id) => attempt(() => withdrawApplication(id))}
          />
        )}
        profile={
          <div className="flex flex-col gap-4">
            <ResumePanel resume={member.resume ?? null} />
            <ProfileEditor member={member} onSave={saveProfile} api />
            <SignInSettings email={member.email} />
          </div>
        }
        membership={
          <Membership
            member={member}
            onSave={(plan) => updateMember({ plan })}
            billing={<MembershipBilling plan={member.plan} hired={member.status === "hired"} />}
            unpaid={!!checkout?.enabled && getMembership(member.plan).price > 0 && !!billing.data && !billing.data.subscription?.live}
            switchNote={(plan) => {
              if (!billing.data?.subscription?.live) return null;
              const price = getMembership(plan).price;
              return price === 0
                ? "Your monthly payment stops. What you have already paid for runs to the end of the month."
                : `Your card is charged $${price} a month from your next bill.`;
            }}
          />
        }
        paid={
          <GettingPaid
            buyouts={allBuyouts
              .filter((b) => b.status === "accepted" || b.status === "paid")
              .map((b) => ({ ...b, employer: b.employerName, amount: toDollars(b.amount) }))}
          />
        }
      />
    </>
  );
}

/** Runs an API action for a button: null when it worked, else the message to show. */
async function attempt(action: () => Promise<unknown>) {
  try {
    await action();
    return null;
  } catch (e) {
    return errorText(e);
  }
}
