"use client";

import {
  Award,
  BadgeCheck,
  KeyRound,
  BellRing,
  Briefcase,
  CalendarDays,
  CircleCheck,
  Clock,
  Hourglass,
  LogOut,
  MapPin,
  PartyPopper,
  Pause,

  Sparkles,
  Users,
} from "lucide-react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/Button";
import { CategoryIcon } from "@/components/jobs/CategoryIcon";
import { cn } from "@/lib/format";
import { dateRange, duration, formatPay, ordinal, shortDate, TIER_LABELS, timeLeft } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { eligibleButForCredentials, matchTier, missingCredentials, placeInLine } from "@/lib/platform/rotation";
import {
  issues,
  memberAvailabilitySchema,
  memberBasicsSchema,
  memberCredentialsSchema,
  memberPlanSchema,
  memberSkillsSchema,
} from "@/lib/platform/schemas";
import { currentMember, employerName, platform } from "@/lib/platform/store";
import type { Buyout, Member, Opening, PlatformState } from "@/lib/platform/types";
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
import { PlatformShell } from "./PlatformShell";
import { Chip, DashboardHero, EmptyPanel, initialsOf, type HeroFocus, KindChip, Panel, PanelTitle, StatTile, Tabs } from "./ui";

type Tab = "overview" | "profile" | "record" | "membership";

export function MemberDashboard() {
  return <PlatformShell role="member">{(state) => <Dashboard state={state} />}</PlatformShell>;
}

function Dashboard({ state }: { state: PlatformState }) {
  const member = currentMember(state);
  const params = useSearchParams();
  const [tab, setTab] = useState<Tab>("overview");
  if (!member) return null;

  const open = state.openings.filter((o) => o.status === "open");
  const offers = open.filter((o) => o.queue.some((e) => e.memberId === member.id && e.state === "offered"));
  const inLine = open
    .map((o) => ({ opening: o, place: placeInLine(o, member.id) }))
    .filter((x): x is { opening: Opening; place: number } => x.place !== null && !offers.includes(x.opening))
    .sort((a, b) => a.place - b.place);
  const references = member.placements.filter((p) => p.reference).length;
  // Buyout offers waiting for an answer, and the latest accepted or paid one.
  const myBuyouts = state.buyouts.filter(
    (b) => b.memberId === member.id && (b.status === "offered" || ((b.status === "accepted" || b.status === "paid") && member.status === "hired")),
  );
  // Openings that fit except for a certificate: show which one would open the door.
  const unlock = member.status === "available"
    ? open
        .filter((o) => eligibleButForCredentials(member, o))
        .map((o) => ({ opening: o, missing: missingCredentials(member, o) }))
    : [];

  function jump(id: string, toTab: Tab = "overview") {
    setTab(toTab);
    setTimeout(() => document.getElementById(id)?.scrollIntoView({ behavior: "smooth", block: "start" }), 80);
  }

  // The one thing most worth doing next, shown in the header.
  function memberFocus(): HeroFocus | null {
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
    if (member!.skills.length < 3)
      return {
        label: "Open more doors",
        icon: Sparkles,
        title: "Add another skill to join more lines",
        action: { label: "Edit profile", onClick: () => setTab("profile") },
      };
    return null;
  }

  return (
    <div className="mt-5">
      {params.get("welcome") && (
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
        subtitle={
          member.status === "available"
            ? `You are in line for ${inLine.length} ${inLine.length === 1 ? "opening" : "openings"}${offers.length ? ` and have ${offers.length} ${offers.length === 1 ? "offer" : "offers"} to answer` : ""}. We tell you the moment one is yours.`
            : member.status === "placed"
              ? "You are on a placement, so you are out of the lines until it ends."
              : member.status === "hired"
                ? "You were hired permanently. You are out of the lines, and welcome back any time."
                : "You are paused, so nothing is offered to you until you switch back on."
        }
        actions={
          <Button variant="outline-light" size="sm" onClick={() => platform.signOut()}>
            <LogOut aria-hidden className="size-4" />
            Sign out
          </Button>
        }
        focus={memberFocus()}
        stats={[
          { label: "Offers to answer", value: offers.length, hint: offers.length ? "answer soon" : undefined, icon: BellRing },
          { label: "In line for", value: inLine.length, hint: inLine.length === 1 ? "opening" : "openings", icon: Users },
          { label: "Placements", value: member.placements.length, hint: `${references} ${references === 1 ? "reference" : "references"}`, icon: Award },
        ]}
      >
        <AvailabilitySwitch member={member} />
      </DashboardHero>

      <div className="mt-6">
        <Tabs<Tab>
          label="Profile sections"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: "overview", label: "Overview", count: offers.length || undefined },
            { id: "profile", label: "Profile and skills" },
            { id: "record", label: "My record", count: member.placements.length },
            { id: "membership", label: "Membership" },
          ]}
        />
      </div>

      <div key={tab} className="content-in mt-6">
        {tab === "overview" && (
          <div className="flex flex-col gap-6">
            <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_21rem]">
            <div className="flex min-w-0 flex-col gap-6">
            {myBuyouts.map((b) => (
              <BuyoutCard key={b.id} buyout={b} state={state} />
            ))}
            {offers.length > 0 && (
              <section aria-labelledby="offers-title">
                <h2 id="offers-title" className="mb-3 scroll-mt-24 font-display text-2xl font-bold tracking-[-0.03em]">
                  {offers.length === 1 ? "This one is yours to accept" : "These are yours to accept"}
                </h2>
                <div className="flex flex-col gap-3">
                  {offers.map((o) => (
                    <OfferCard key={o.id} opening={o} member={member} state={state} />
                  ))}
                </div>
              </section>
            )}

            <Panel>
              <PanelTitle id="line-title">Your place in line</PanelTitle>
              {inLine.length === 0 ? (
                <EmptyPanel icon={Hourglass} title="Nothing in line right now">
                  {member.status === "available"
                    ? "When an opening matches one of your three skills, you join its line automatically."
                    : "You are not available, so you are not in any lines. Switch to available above when you are ready."}
                </EmptyPanel>
              ) : (
                <ul className="flex flex-col divide-y divide-line">
                  {inLine.map(({ opening, place }) => (
                    <LineRow key={opening.id} opening={opening} place={place} member={member} state={state} />
                  ))}
                </ul>
              )}
              <p className="mt-5 text-sm text-mute">
                Places are set by skill match, then city, then who has waited longest. Nobody can be moved
                ahead by hand, and your plan never changes your place.
              </p>
            </Panel>
            {unlock.length > 0 && (
              <Panel>
                <PanelTitle>Open more doors</PanelTitle>
                <ul className="flex flex-col gap-3">
                  {unlock.map(({ opening, missing }) => {
                    const renew = member.credentials.some((c) => missing.some((m) => m.toLowerCase() === c.name.toLowerCase()));
                    return (
                      <li key={opening.id} className="flex flex-wrap items-center gap-4 rounded-xl bg-surface p-4">
                        <span className="grid size-10 shrink-0 place-items-center rounded-full bg-accent text-fg">
                          <KeyRound aria-hidden className="size-4" />
                        </span>
                        <div className="min-w-0 flex-1">
                          <p className="font-medium text-fg">
                            {renew ? "Renew" : "Get"} {missing.join(" and ")} to join the line for {opening.title}
                          </p>
                          <p className="text-sm text-ink-soft">
                            {employerName(state, opening.employerId)} · {opening.location} · {dateRange(opening.start, opening.end)}
                          </p>
                        </div>
                        <Button size="sm" variant="outline" onClick={() => setTab("profile")}>
                          {renew ? "Update certificate" : "Add certificate"}
                        </Button>
                      </li>
                    );
                  })}
                </ul>
              </Panel>
            )}
            </div>
            <aside aria-label="Your profile at a glance" className="flex flex-col gap-4 lg:sticky lg:top-24">
              <ProfileCard member={member} onEdit={() => setTab("profile")} />
              <HowTheLineWorks />
            </aside>
            </div>
          </div>
        )}
        {tab === "profile" && <ProfileEditor member={member} />}
        {tab === "record" && <Record member={member} />}
        {tab === "membership" && <Membership member={member} />}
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

function ProfileCard({ member, onEdit }: { member: Member; onEdit: () => void }) {
  const plan = getMembership(member.plan);
  return (
    <div className="overflow-hidden rounded-[1rem] border border-line bg-paper">
      <div className="on-ink relative bg-ink px-6 pt-6 pb-14 text-paper">
        <p className="text-sm text-white/75">{plan.name} member</p>
        <p className="mt-0.5 font-display text-xl font-bold tracking-[-0.03em]">{member.name}</p>
        {member.headline && <p className="mt-1 text-sm text-white/80">{member.headline}</p>}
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
                  {sk.field} · {sk.years} {sk.years === 1 ? "year" : "years"}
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
                      {[c.issuer, c.year].filter(Boolean).join(", ")}
                      {expired ? " · Expired" : c.verified ? " · Checked" : c.proof ? " · Waiting for a check" : " · Upload proof"}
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
      <ol className="mt-4 flex flex-col gap-4">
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

/** Available or paused, right in the header. Placed and hired members see their state instead. */
function AvailabilitySwitch({ member }: { member: Member }) {
  if (member.status === "placed" || member.status === "hired") {
    return (
      <span className="inline-flex items-center gap-2 rounded-full bg-white/15 px-3 py-1.5 text-sm font-medium">
        {member.status === "placed" ? <Briefcase aria-hidden className="size-4" /> : <PartyPopper aria-hidden className="size-4" />}
        {member.status === "placed" ? "On a placement" : "Hired permanently"}
        <button
          type="button"
          onClick={() => platform.setMemberStatus(member.id, "available")}
          className="ml-1 underline underline-offset-4 hover:text-white"
        >
          {member.status === "hired" ? "I am looking again" : "I am available again"}
        </button>
      </span>
    );
  }
  const options = [
    { id: "available", label: "Available", icon: CircleCheck },
    { id: "paused", label: "Paused", icon: Pause },
  ] as const;
  return (
    <div role="radiogroup" aria-label="Your availability" className="inline-flex rounded-full bg-white/10 p-1 ring-1 ring-white/15">
      {options.map((o) => {
        const on = member.status === o.id;
        return (
          <button
            key={o.id}
            type="button"
            role="radio"
            aria-checked={on}
            onClick={() => platform.setMemberStatus(member.id, o.id)}
            className={cn(
              "inline-flex h-8 items-center gap-1.5 rounded-full px-3.5 text-sm font-medium transition-colors",
              on ? "bg-paper text-ink" : "text-white/80 hover:text-white",
            )}
          >
            <o.icon aria-hidden className="size-4" />
            {o.label}
          </button>
        );
      })}
    </div>
  );
}

function OfferCard({ opening, member, state }: { opening: Opening; member: Member; state: PlatformState }) {
  const entry = opening.queue.find((e) => e.memberId === member.id)!;
  const [confirmPass, setConfirmPass] = useState(false);
  return (
    <article className="overflow-hidden rounded-[1rem] border-2 border-accent bg-paper">
      <div className="flex flex-wrap items-center justify-between gap-2 bg-accent-soft px-5 py-3 sm:px-6">
        <p className="flex items-center gap-2 font-medium text-fg">
          <Clock aria-hidden className="size-4 text-accent-deep" />
          Answer {entry.respondBy ? timeLeft(entry.respondBy) : "soon"}
        </p>
        <Chip tone="ink">Matched on your {TIER_LABELS[entry.tier].toLowerCase()}</Chip>
      </div>
      <div className="p-5 sm:p-6">
        <div className="flex items-start gap-4">
          <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-ink text-paper">
            <CategoryIcon category={opening.field} className="size-5" />
          </span>
          <div className="min-w-0">
            <h3 className="font-display text-2xl leading-tight font-bold tracking-[-0.03em]">{opening.title}</h3>
            <p className="mt-1 text-ink-soft">{employerName(state, opening.employerId)}</p>
          </div>
        </div>
        <dl className="mt-5 grid grid-cols-2 gap-3 sm:grid-cols-4">
          <Fact icon={CalendarDays} label="When" value={dateRange(opening.start, opening.end)} />
          <Fact icon={Hourglass} label="How long" value={duration(opening.start, opening.end)} />
          <Fact icon={MapPin} label="Where" value={`${opening.location}, ${opening.workplace.toLowerCase()}`} />
          <Fact icon={Sparkles} label="Pay" value={formatPay(opening.pay)} />
        </dl>
        <p className="mt-5 leading-relaxed text-ink-soft">{opening.summary}</p>
        {opening.coverReason && (
          <p className="mt-3 text-sm text-ink-soft">
            <strong className="font-medium text-fg">Cover for:</strong> {opening.coverReason.toLowerCase()}. The
            regular person keeps their job and returns when this ends.
          </p>
        )}
        {opening.requiredCredentials.length > 0 && (
          <p className="mt-4 flex flex-wrap items-center gap-2 text-sm text-ink-soft">
            <span className="font-medium text-fg">Required:</span>
            {opening.requiredCredentials.map((c) => (
              <Chip key={c} tone="success">
                <BadgeCheck aria-hidden className="size-3.5" />
                {c}, you hold it
              </Chip>
            ))}
          </p>
        )}
        {opening.requirements.length > 0 && (
          <ul className="mt-4 flex flex-wrap gap-2">
            {opening.requirements.map((r) => (
              <li key={r}>
                <Chip>{r}</Chip>
              </li>
            ))}
          </ul>
        )}
        <div className="mt-6 flex flex-col gap-2 sm:flex-row">
          <Button size="lg" onClick={() => platform.respondToOffer(opening.id, member.id, true)}>
            <CircleCheck aria-hidden className="size-4" />
            Yes, I will take it
          </Button>
          {confirmPass ? (
            <div className="flex flex-col gap-2 rounded-xl bg-surface p-3 sm:flex-row sm:items-center">
              <p className="text-sm text-fg">Pass this to the next person in line?</p>
              <div className="flex gap-2">
                <Button size="sm" variant="primary" onClick={() => platform.respondToOffer(opening.id, member.id, false)}>
                  Yes, pass
                </Button>
                <Button size="sm" variant="ghost" onClick={() => setConfirmPass(false)}>
                  Keep it
                </Button>
              </div>
            </div>
          ) : (
            <Button size="lg" variant="outline" onClick={() => setConfirmPass(true)}>
              Not this time
            </Button>
          )}
        </div>
        <p className="mt-3 text-sm text-mute">
          Passing never counts against you. You keep your place for everything else.
        </p>
      </div>
    </article>
  );
}

function Fact({ icon: Icon, label, value }: { icon: typeof Clock; label: string; value: string }) {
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

function LineRow({ opening, place, member, state }: { opening: Opening; place: number; member: Member; state: PlatformState }) {
  const tier = matchTier(member, opening) ?? 0;
  const ahead = place - 1;
  return (
    <li className="flex flex-wrap items-center gap-4 py-4 first:pt-0 last:pb-0">
      <div className="flex w-16 shrink-0 flex-col items-center rounded-xl bg-surface py-2">
        <span className="font-display text-2xl leading-none font-bold tabular-nums">{ordinal(place)}</span>
        <span className="mt-1 text-xs text-mute">in line</span>
      </div>
      <div className="min-w-0 flex-1">
        <p className="font-medium text-fg">{opening.title}</p>
        <p className="mt-0.5 text-sm text-ink-soft">
          {employerName(state, opening.employerId)} · {opening.location} · {dateRange(opening.start, opening.end)}
        </p>
        <p className="mt-1.5 flex flex-wrap gap-1.5">
          <KindChip kind={opening.kind} />
          <Chip>{TIER_LABELS[tier]}</Chip>
          <Chip>{formatPay(opening.pay)}</Chip>
        </p>
      </div>
      <p className="w-full text-sm text-ink-soft sm:w-auto sm:max-w-[12rem] sm:text-right">
        {ahead === 0 ? "You are next." : `${ahead} ${ahead === 1 ? "person" : "people"} ahead of you`}
      </p>
    </li>
  );
}

function ProfileEditor({ member }: { member: Member }) {
  const [draft, setDraft] = useState<MemberDraft>(() => draftFromMember(member));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState(false);
  const props = {
    value: draft,
    onChange: (p: Partial<MemberDraft>) => {
      setSaved(false);
      setDraft((d) => ({ ...d, ...p }));
    },
    errors,
  };

  function save(e: FormEvent) {
    e.preventDefault();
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
      return;
    }
    const { plan: _plan, ...rest } = input as unknown as Member;
    void _plan;
    platform.updateMember(member.id, rest);
    setSaved(true);
  }

  return (
    <form noValidate onSubmit={save} className="flex flex-col gap-4">
      <Panel>
        <PanelTitle>About you</PanelTitle>
        <BasicsSection {...props} />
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
      <div className="sticky bottom-4 z-10 flex items-center justify-end gap-3 rounded-full border border-line bg-paper/95 p-2 pl-5 shadow-pop backdrop-blur">
        <p role="status" className="mr-auto text-sm text-ink-soft">
          {saved ? "Saved. Your lines are updated." : "Changes update your place in every line."}
        </p>
        <Button type="submit">Save profile</Button>
      </div>
    </form>
  );
}

function Record({ member }: { member: Member }) {
  const months = member.placements.reduce((sum, p) => {
    if (!p.end) return sum;
    return sum + Math.max(0, (Date.parse(p.end) - Date.parse(p.start)) / (30 * 86_400_000));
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
                  {p.employer} · {p.start === p.end ? shortDate(p.start, true) : `${shortDate(p.start, true)} to ${p.end ? shortDate(p.end, true) : "now"}`}
                </p>
                <p className="mt-1.5">
                  {p.hired && <Chip tone="ink" className="mr-1.5">Hired permanently</Chip>}
                  {p.reference ? <Chip tone="success">Reference given</Chip> : <Chip>Reference pending</Chip>}
                </p>
              </li>
            ))}
          </ol>
        )}
      </Panel>
    </div>
  );
}

function Membership({ member }: { member: Member }) {
  const [draft, setDraft] = useState<MemberDraft>(() => draftFromMember(member));
  const [saved, setSaved] = useState(false);
  const plan = getMembership(member.plan);
  return (
    <div className="flex flex-col gap-4">
      <div className="on-ink flex flex-col gap-1 rounded-[1rem] bg-ink p-6 text-paper sm:p-7">
        <p className="text-white/75">Current plan</p>
        <p className="font-display text-3xl font-bold tracking-[-0.04em]">
          {plan.name} · {plan.price === 0 ? "Free" : `$${plan.price}/month`}
        </p>
        <p className="text-white/80">Member since {shortDate(member.joined, true)}</p>
      </div>
      <Panel>
        <PanelTitle>Change plan</PanelTitle>
        <PlanSection
          value={draft}
          errors={{}}
          onChange={(p) => {
            setSaved(false);
            setDraft((d) => ({ ...d, ...p }));
          }}
        />
        <div className="mt-6 flex flex-wrap items-center justify-end gap-3">
          <p role="status" className="text-sm text-ink-soft">
            {saved ? "Plan updated." : ""}
          </p>
          <Button
            disabled={draft.plan === member.plan}
            onClick={() => {
              if (memberPlanSchema.safeParse(draft).success) {
                platform.updateMember(member.id, { plan: draft.plan });
                setSaved(true);
              }
            }}
          >
            Switch to {getMembership(draft.plan).name}
          </Button>
        </div>
        <p className="mt-4 text-sm text-mute">
          Billing, receipts and cancelling through Stripe arrive with the backend.{" "}
          <Link href="/#contact" className="underline underline-offset-4">
            Questions? Contact us.
          </Link>
        </p>
      </Panel>
    </div>
  );
}

function BuyoutCard({ buyout, state }: { buyout: Buyout; state: PlatformState }) {
  const employer = employerName(state, buyout.employerId);
  const amount = `$${buyout.amount.toLocaleString("en-CA")}`;
  if (buyout.status !== "offered") {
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
            {buyout.status === "paid"
              ? `Your ${amount} startup money has been paid to you. Go and get set for your new job.`
              : `Your ${amount} startup money is on its way, for your outfit, travel and lunches in your first weeks.`}
          </p>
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
        <p className="mt-1 text-ink-soft">As {buyout.role}</p>
        {buyout.message && <p className="mt-4 rounded-xl bg-surface px-4 py-3 text-fg">&ldquo;{buyout.message}&rdquo;</p>}
        <div className="mt-5 flex flex-wrap items-center gap-4 rounded-xl border border-line p-4">
          <span className="font-display text-3xl font-bold tracking-[-0.04em] text-ink tabular-nums">{amount}</span>
          <span className="max-w-sm text-sm text-ink-soft">
            They buy out your contract with Job Rotator, and every dollar is paid to you as startup money for your
            new job.
          </span>
        </div>
        <div className="mt-6 flex flex-col gap-2 sm:flex-row">
          <Button size="lg" onClick={() => platform.respondToBuyout(buyout.id, true)}>
            <CircleCheck aria-hidden className="size-4" />
            Accept the permanent job
          </Button>
          <Button size="lg" variant="outline" onClick={() => platform.respondToBuyout(buyout.id, false)}>
            Stay in the rotation
          </Button>
        </div>
        <p className="mt-3 text-sm text-mute">Saying no keeps your place in every line.</p>
      </div>
    </article>
  );
}
