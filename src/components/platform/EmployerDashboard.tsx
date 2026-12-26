"use client";

import {
  BellRing,
  Briefcase,
  CalendarCheck,
  CircleCheck,
  CircleSlash,
  Clock,
  Handshake,
  Mail,
  Megaphone,
  Plus,
  RefreshCw,
  Send,
  Siren,
  SkipForward,
  Users,
  UserRoundCheck,
} from "lucide-react";
import Link from "next/link";
import { useMemo, useState, type ReactNode } from "react";
import { HiringSign } from "@/components/illustrations/Spots";
import { FileButton } from "@/components/files/FileButton";
import { CompanyPayments, CompanyReceipts, owed as isOwed, type CompanyBuyout } from "@/components/payments/CompanyPayments";
import { PayButton } from "@/components/payments/PayButton";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Skeleton } from "@/components/ui/Skeleton";
import { getPlan } from "@/lib/plans";
import { remoteEnabled } from "@/lib/platform";
import {
  candidateResume,
  decideCandidate,
  editOpening,
  endWorkFor,
  featureOpening,
  giveReference,
  offerAgain,
  offerBuyout,
  passOnNext,
  payBuyout,
  postOpening,
  setOpeningStatus,
  updateEmployer,
  useCheckoutConfig,
  useMyBuyouts,
  useMyEmployer,
  useMyOpenings,
  useEmployerActivity,
  useOpeningLine,
  usePlaced,
  withdrawBuyout,
  type OpeningWithCounts,
} from "@/lib/platform/remote";
import { openingToApi, payToApi, peopleFromPlaced, summaryToCard, toCents, toDollars } from "@/lib/platform/remoteViews";
import { businessDay, queueCounts } from "@/lib/platform/rotation";
import { currentEmployer, platform, type NewOpening } from "@/lib/platform/store";
import type { Employer, Member, OpeningStatus, PlatformState, RotationPlan } from "@/lib/platform/types";
import { isFuture, shortDate, timeLeft } from "@/lib/platform/format";
import { toast } from "@/lib/toast";
import { errorText } from "@/lib/useSave";
import { ActivityFeed, ActivityList, type ActivityEvent } from "./ActivityFeed";
import { BuyoutControl, BuyoutControlView, cleanRole } from "./BuyoutControl";
import { CompanyDetails } from "./CompanyDetails";
import { GiveReference } from "./GiveReference";
import { OpeningCard, OpeningCardView } from "./OpeningCard";
import { OpeningForm } from "./OpeningForm";
import { DashboardSkeleton, PlatformShell, RemoteShell, SignOutButton } from "./PlatformShell";
import { Applicants } from "./Resume";
import { RotationLineView, type LineRow } from "./RotationLine";
import { DashboardHero, EmptyPanel, initialsOf, Panel, PanelTitle, revealTabs, Tabs, useTab, type HeroFocus } from "./ui";

const TABS = ["openings", "people", "payments", "post"] as const;
type Tab = (typeof TABS)[number];

export function EmployerDashboard() {
  // Decided at build time: the API when Clerk is on, the demo store otherwise.
  if (remoteEnabled)
    return (
      <RemoteShell role="employer">
        <RemoteEmployerDashboard />
      </RemoteShell>
    );
  return (
    <PlatformShell role="employer">
      {(state) => <Dashboard state={state} />}
    </PlatformShell>
  );
}

/** Demo: everything comes from the browser store. */
function Dashboard({ state }: { state: PlatformState }) {
  const employer = currentEmployer(state);
  const members = useMemo(() => new Map(state.members.map((m) => [m.id, m])), [state.members]);
  if (!employer) return null;

  const mine = state.openings.filter((o) => o.employerId === employer.id);
  const myBuyouts = state.buyouts.filter((b) => b.employerId === employer.id);
  const people = peopleFor(state, employer.id, employer.name);
  const hiredCount = myBuyouts.filter((b) => b.status === "accepted" || b.status === "paid").length;
  const live = mine.filter((o) => o.status === "open" || o.status === "paused");
  const past = mine.filter((o) => o.status === "filled" || o.status === "closed");
  const totals = live.reduce(
    (t, o) => {
      const c = queueCounts(o);
      return { line: t.line + c.waiting + c.offered, offers: t.offers + c.offered };
    },
    { line: 0, offers: 0 },
  );

  const review = live.map((o) => ({ title: o.title, count: queueCounts(o).toReview })).find((o) => o.count > 0);
  // The offer closest to its deadline.
  const waiting = live
    .flatMap((o) => o.queue.map((e, i) => ({ o, e, n: i + 1 })))
    .filter((x) => x.e.state === "offered" && x.e.respondBy)
    .sort((a, b) => a.e.respondBy!.localeCompare(b.e.respondBy!))[0];

  return (
    <EmployerView
      employer={employer}
      stats={{
        rotating: live.filter((o) => o.status === "open").length,
        line: totals.line,
        offers: totals.offers,
        filled: past.filter((o) => o.status === "filled").length,
        hired: hiredCount,
        openings: mine.length,
        people: people.length,
      }}
      review={review ?? null}
      waiting={
        waiting
          ? {
              title: `${waiting.o.title}: offer out to ${members.get(waiting.e.memberId)?.name.split(" ")[0] ?? `candidate ${waiting.n}`}`,
              meta: `If they say no or do not answer ${timeLeft(waiting.e.respondBy!)}, it moves to the next person.`,
            }
          : null
      }
      openings={(justPosted) => ({
        live: live.map((o) => (
          <OpeningCard key={o.id} opening={o} members={members} view="employer" defaultOpen={o.id === justPosted} />
        )),
        past: past.map((o) => <OpeningCard key={o.id} opening={o} members={members} view="employer" />),
      })}
      people={<PeopleList employerId={employer.id} employerName={employer.name} people={people} />}
      buyouts={myBuyouts.map((b) => ({ id: b.id, name: members.get(b.memberId)?.name ?? "Member", role: b.role, amount: b.amount, status: b.status }))}
      activity={<ActivityFeed state={state} openings={mine} view="employer" limit={7} />}
      onPost={(input) => platform.postOpening(input).id}
    />
  );
}

type EmployerStats = { rotating: number; line: number; offers: number; filled: number; hired: number; openings: number; people: number };

/**
 * The hiring dashboard's layout, whichever store feeds it. The caller works
 * out the numbers and renders the opening cards, people and activity;
 * `onPost` saves a new opening and gives back its id (or throws).
 */
function EmployerView({
  employer,
  stats,
  review,
  waiting,
  openings,
  people,
  buyouts,
  receipts,
  activity,
  details,
  onPost,
}: {
  employer: Employer;
  stats: EmployerStats;
  /** The first role with people waiting to be accepted into its group. */
  review: { title: string; count: number } | null;
  waiting: { title: string; meta: string } | null;
  openings: (justPosted: string | null) => { live: ReactNode[]; past: ReactNode[] };
  people: ReactNode;
  buyouts: CompanyBuyout[];
  /** What the company has paid for on the site. Left out in the demo, which takes no payment. */
  receipts?: ReactNode;
  activity: ReactNode;
  /** The button that opens the company's own details. */
  details?: ReactNode;
  onPost: (input: NewOpening) => string | Promise<string>;
}) {
  const [tab, setTab] = useTab<Tab>(TABS, "openings");
  const [justPosted, setJustPosted] = useState<string | null>(null);
  const [postedRotation, setPostedRotation] = useState(false);
  const [coverToday, setCoverToday] = useState(false);
  const cards = openings(justPosted);
  const toPay = buyouts.filter(isOwed);
  // Beside a short page the activity list leaves a hole under it, so there it goes underneath instead.
  const activityBelow = tab === "people" || tab === "payments" || (tab === "openings" && stats.openings < 3);
  const recent = (
    <Panel className="p-5 sm:p-6">
      <h2 className="mb-5 font-display text-lg font-bold tracking-[-0.02em]">Recent activity</h2>
      {activity}
    </Panel>
  );

  /** For the shortcuts outside the tabs themselves. */
  function show(next: Tab) {
    setTab(next);
    revealTabs();
  }

  // People to choose first (nothing moves until then), then the offer closest to its deadline, or the same-day cover shortcut.
  function employerFocus(): HeroFocus {
    if (review)
      return {
        label: "Waiting for you",
        icon: UserRoundCheck,
        title: `${review.count} ${review.count === 1 ? "person" : "people"} to review for ${review.title}`,
        meta: "Accept who you want in the group. Turns are only offered to people you accept.",
        action: { label: "See your openings", onClick: () => show("openings") },
      };
    const owed = buyouts.find((b) => b.pay);
    if (owed)
      return {
        label: "Waiting for you",
        icon: Handshake,
        title: `Pay the buyout for ${owed.name}`,
        meta: `They said yes. The $${owed.amount.toLocaleString("en-CA")} goes to them as startup money.`,
        action: { label: "Go to payment", onClick: () => show("payments") },
      };
    if (waiting)
      return {
        label: "Waiting on an answer",
        icon: BellRing,
        title: waiting.title,
        meta: waiting.meta,
        action: { label: "See your openings", onClick: () => show("openings") },
      };
    return {
      label: "Quick action",
      icon: Siren,
      title: "Someone called in sick?",
      meta: "Post same-day cover and the first person in line gets it.",
      action: { label: "Need cover today", onClick: () => { setCoverToday(true); show("post"); } },
    };
  }

  async function post(input: NewOpening) {
    const id = await onPost(input);
    setCoverToday(false);
    setJustPosted(id);
    setPostedRotation(!!input.rotation);
    toast(`${input.title} is live.`);
    show("openings");
    window.scrollTo({ top: 0, behavior: "smooth" });
  }

  return (
    <div className="mt-5">
      <DashboardHero
        initials={initialsOf(employer.name)}
        eyebrow="Hiring dashboard"
        title={employer.name}
        subtitle={`${employer.contact} · ${employer.location}. Post once and the rotation offers it in order.`}
        actions={
          <>
            <Button
              variant="light"
              size="sm"
              onClick={() => {
                setCoverToday(false);
                show("post");
              }}
            >
              <Plus aria-hidden className="size-4" />
              Post an opening
            </Button>
            {details}
            <SignOutButton />
          </>
        }
        focus={employerFocus()}
        stats={[
          { label: "Rotating now", value: stats.rotating, icon: RefreshCw },
          { label: "People in line", value: stats.line, icon: Users },
          { label: "Offers out", value: stats.offers, hint: stats.offers ? "waiting" : undefined, icon: BellRing },
          { label: "Filled", value: stats.filled, hint: stats.hired ? `${stats.hired} hired` : undefined, icon: CircleCheck },
        ]}
      />

      <div className="mt-8">
        <Tabs<Tab>
          label="Hiring"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: "openings", label: "Openings", count: stats.openings },
            { id: "people", label: "Your people", count: stats.people },
            { id: "payments", label: "Payments", count: toPay.length || undefined },
            { id: "post", label: "Post an opening" },
          ]}
        />
      </div>

      <div className="mt-6 grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <div key={tab} className="content-in flex min-w-0 flex-col gap-4">
        {tab === "people" ? (
          people
        ) : tab === "payments" ? (
          <CompanyPayments buyouts={buyouts} onPeople={() => show("people")} receipts={receipts} />
        ) : tab === "openings" ? (
          <div className="flex flex-col gap-3">
            {justPosted && (
              <p role="status" className="flex animate-rise items-start gap-2 rounded-[0.875rem] bg-[#e6f4ec] px-4 py-3 font-medium text-success">
                <CircleCheck aria-hidden className="mt-0.5 size-4 shrink-0" />
                <span>
                  Posted. It is live on the{" "}
                  <Link href="/jobs" className="underline underline-offset-4">
                    job board
                  </Link>{" "}
                  {postedRotation
                    ? "and people who match are in line. Choose who joins the group below."
                    : "and the first person in line has been offered it."}
                </span>
              </p>
            )}
            {stats.openings === 0 ? (
              <EmptyPanel icon={Briefcase} art={<HiringSign className="w-40 sm:w-44" />} title="No openings yet">
                Post your first opening and it is offered to the best-matched person straight away.
              </EmptyPanel>
            ) : (
              <>
                {cards.live}
                {cards.past.length > 0 && (
                  <>
                    <h2 className="mt-6 mb-1 font-display text-xl font-bold tracking-[-0.03em]">Filled and closed</h2>
                    {cards.past}
                  </>
                )}
              </>
            )}
          </div>
        ) : (
          <Panel>
            <PanelTitle>Post an opening</PanelTitle>
            <OpeningForm
              key={coverToday ? "cover" : "blank"}
              employer={employer}
              coverToday={coverToday}
              onCancel={() => setTab("openings")}
              onSubmit={post}
            />
          </Panel>
        )}
        {activityBelow && recent}
        </div>

        <aside aria-label="Activity and shortcuts" className="flex flex-col gap-4 lg:sticky lg:top-24">
          <div className="on-ink relative overflow-hidden rounded-[1rem] bg-ink p-6 text-paper">
            <span className="grid size-11 place-items-center rounded-full bg-white/15 text-paper">
              <Siren aria-hidden className="size-5" />
            </span>
            <p className="mt-4 font-display text-xl font-bold tracking-[-0.03em]">Someone called in sick?</p>
            <p className="mt-1.5 text-sm text-white/80">
              Post same-day cover and the first person in line gets it within minutes. Their job stays theirs.
            </p>
            <Button
              variant="light"
              className="mt-5 w-full"
              onClick={() => {
                setCoverToday(true);
                show("post");
              }}
            >
              Need cover today
            </Button>
          </div>
          <Panel className="p-5 sm:p-6">
            <h2 className="font-display text-lg font-bold tracking-[-0.02em]">Hiring permanently</h2>
            <p className="mt-1 text-sm text-ink-soft">
              Want to keep someone who worked for you? Buy out their contract with Job Rotator. The buyout is paid
              to them as startup money for the new job.
            </p>
            <Button size="sm" variant="outline" className="mt-4" onClick={() => show("people")}>
              <Handshake aria-hidden className="size-4" />
              Request a buyout
            </Button>
            {buyouts.length > 0 && (
              <button
                type="button"
                onClick={() => show("payments")}
                className="mt-3 block text-sm font-medium text-ink underline underline-offset-4"
              >
                {toPay.length > 0 ? `${toPay.length} ${toPay.length === 1 ? "buyout" : "buyouts"} to pay` : "See your buyouts"}
              </button>
            )}
          </Panel>
          {!activityBelow && recent}
        </aside>
      </div>
    </div>
  );
}

type Person = { member: Member; roles: string[]; openingId: string | null; since: string };

/**
 * Everyone who has worked for this employer: people who said yes to one of
 * its openings, and members whose placement history includes it.
 */
function peopleFor(state: PlatformState, employerId: string, employerName: string): Person[] {
  const byId = new Map<string, Person>();
  const add = (member: Member | undefined, role: string, openingId: string | null, since: string) => {
    if (!member) return;
    const existing = byId.get(member.id);
    if (existing) {
      if (!existing.roles.includes(role)) existing.roles.push(role);
      if (since > existing.since) existing.since = since;
      return;
    }
    byId.set(member.id, { member, roles: [role], openingId, since });
  };
  const members = new Map(state.members.map((m) => [m.id, m]));
  for (const o of state.openings.filter((x) => x.employerId === employerId)) {
    for (const e of o.queue.filter((q) => q.state === "accepted")) add(members.get(e.memberId), o.title, o.id, o.start);
  }
  for (const m of state.members) {
    for (const p of m.placements.filter((pl) => pl.employer === employerName)) add(m, p.title, p.openingId, p.start);
  }
  return [...byId.values()].sort((a, b) => b.since.localeCompare(a.since));
}

function PeopleList({
  employerId,
  employerName,
  people,
}: {
  employerId: string;
  employerName: string;
  people: Person[];
}) {
  return (
    <PeopleListView
      employerName={employerName}
      people={people.map(({ member, roles, openingId, since }) => ({
        key: member.id,
        name: member.name,
        roles,
        since,
        email: member.email,
        control: <BuyoutControl member={member} employerId={employerId} openingId={openingId} role={roles[0]} label="Request buyout" />,
      }))}
    />
  );
}

type PersonRow = { key: string; name: string; roles: string[]; since: string; email?: string; reference?: ReactNode; control: ReactNode };

function PeopleListView({ employerName, people }: { employerName: string; people: PersonRow[] }) {
  if (people.length === 0)
    return (
      <EmptyPanel icon={Users} title="Nobody has worked for you yet">
        When someone says yes to one of your openings, they appear here and you can hire them permanently.
      </EmptyPanel>
    );
  return (
    <div className="flex flex-col gap-3">
      <p className="text-ink-soft">
        People who have worked for {employerName}. To keep someone, request a buyout of their contract with Job
        Rotator; every dollar goes to them as startup money.
      </p>
      <ul className="flex flex-col gap-3">
        {people.map(({ key, name, roles, since, email, reference, control }) => (
          <li key={key} className="rounded-[1rem] border border-line bg-paper p-5 shadow-soft">
            <div className="flex flex-wrap items-start justify-between gap-4">
              <div className="flex min-w-0 items-start gap-3.5">
                <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-surface font-display text-sm font-bold text-ink">
                  {name.split(" ").map((p) => p[0]).slice(0, 2).join("")}
                </span>
                <div className="min-w-0">
                  <p className="font-medium text-fg">{name}</p>
                  <p className="text-sm text-ink-soft">
                    {roles.join(", ")} · since {shortDate(since, true)}
                  </p>
                  {email && (
                    <a
                      href={`mailto:${email}`}
                      className="mt-1 inline-flex items-center gap-1.5 text-sm text-ink underline-offset-4 hover:underline"
                    >
                      <Mail aria-hidden className="size-3.5" />
                      {email}
                    </a>
                  )}
                  {reference && <div className="mt-3">{reference}</div>}
                </div>
              </div>
              {control}
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}

/* ---------- on the API ---------- */

/**
 * API: the signed-in employer's company, openings, placed people and
 * buyouts. Employers get a first name for the people in their lines, and
 * contact details once someone says yes.
 */
function RemoteEmployerDashboard() {
  const employer = useMyEmployer();
  const openings = useMyOpenings();
  const placed = usePlaced();
  const activityData = useEmployerActivity().data;
  const buyouts = useMyBuyouts();
  const checkout = useCheckoutConfig().data;
  const failed = employer.error ?? openings.error ?? placed.error ?? buyouts.error;

  if (!employer.data || !openings.data) {
    return failed ? (
      <div className="mt-8">
        <FormMessage status="error" message={errorText(failed)} />
      </div>
    ) : (
      <DashboardSkeleton role="employer" />
    );
  }

  const me = employer.data;
  const mine = openings.data;
  const sent = buyouts.data ?? [];
  const canPay = checkout?.enabled ?? false;
  const live = mine.filter((o) => o.opening.status === "open" || o.opening.status === "paused");
  const past = mine.filter((o) => o.opening.status === "filled" || o.opening.status === "closed");
  const people = peopleFromPlaced(placed.data ?? []);
  const next = activityData?.next ?? null;
  const today = businessDay(new Date());
  /** Their latest work here that has started: what a reference is for. */
  const lastWorked = (memberId: string) =>
    (placed.data ?? []).filter((p) => p.memberId === memberId && p.start <= today).sort((a, b) => b.start.localeCompare(a.start))[0];

  const card = (o: OpeningWithCounts, justPosted: string | null) => (
    <OpeningCardView
      key={o.opening.id}
      opening={summaryToCard(o.opening)}
      counts={o.counts}
      applications={o.applications}
      defaultOpen={o.opening.id === justPosted}
      line={
        <>
          <RemoteLine
            id={o.opening.id}
            status={o.opening.status}
            requiredCredentials={o.opening.requiredCredentials}
            rotation={o.opening.rotation ?? null}
            openToAnyone={o.opening.openToAnyone}
            dates={{ start: o.opening.start, end: o.opening.end }}
          />
          {!!o.applications && <Applicants openingId={o.opening.id} />}
        </>
      }
      featuredUntil={isFuture(o.featuredUntil) ? o.featuredUntil : null}
      feature={
        canPay && !isFuture(o.featuredUntil) ? (
          <PayButton size="sm" variant="outline" checkout={() => featureOpening(o.opening.id)}>
            Feature for 30 days, ${getPlan("featured").price}
          </PayButton>
        ) : undefined
      }
      onEdit={(changes) => editOpening(o.opening.id, { ...changes, pay: payToApi(changes.pay) })}
      canEndWork
      onSetStatus={(status, endWork) => setOpeningStatus(o.opening.id, status, endWork)}
    />
  );

  const activity: ActivityEvent[] = (activityData?.events ?? []).map((e) => {
    const who = e.firstName ?? `Candidate ${e.candidate}`;
    switch (e.kind) {
      case "offered":
        return { at: e.at, icon: Send, tone: "bg-accent-soft text-accent-deep", text: `Offer sent to ${who}`, detail: e.title };
      case "accepted":
        return { at: e.at, icon: CircleCheck, tone: "bg-[#e6f4ec] text-success", text: `${who} said yes`, detail: e.title };
      case "declined":
        return { at: e.at, icon: CircleSlash, tone: "bg-surface text-ink-soft", text: `${who} is not taking it, so it moved on`, detail: e.title };
      case "ended":
        return { at: e.at, icon: CalendarCheck, tone: "bg-surface text-ink-soft", text: `${who}'s work ended early`, detail: e.title };
      case "skipped":
        return { at: e.at, icon: SkipForward, tone: "bg-surface text-ink-soft", text: `You passed on ${who}`, detail: e.title };
      case "expired":
        return { at: e.at, icon: Clock, tone: "bg-surface text-ink-soft", text: `No answer from ${who}, so it moved on`, detail: e.title };
      case "filled":
        return { at: e.at, icon: CircleCheck, tone: "bg-[#e6f4ec] text-success", text: `${e.title} is filled`, detail: "" };
      default:
        return { at: e.at, icon: Megaphone, tone: "bg-surface text-ink", text: `You posted ${e.title}`, detail: `${e.matched ?? 0} matched in line` };
    }
  });

  return (
    <>
      {failed && (
        <div className="mt-5">
          <FormMessage status="error" message={errorText(failed)} />
        </div>
      )}
      <EmployerView
        employer={me}
        stats={{
          rotating: live.filter((o) => o.opening.status === "open").length,
          line: live.reduce((n, o) => n + o.counts.waiting + o.counts.offered, 0),
          offers: live.reduce((n, o) => n + o.counts.offered, 0),
          filled: past.filter((o) => o.opening.status === "filled").length,
          hired: sent.filter((b) => b.status === "accepted" || b.status === "paid").length,
          openings: mine.length,
          people: people.length,
        }}
        review={
          live.map((o) => ({ title: o.opening.title, count: o.counts.toReview })).find((o) => o.count > 0) ?? null
        }
        waiting={
          next
            ? {
                title: `${next.title}: offer out to ${next.firstName ?? `candidate ${next.candidate}`}`,
                meta: `If they say no or do not answer ${timeLeft(next.respondBy)}, it moves to the next person.`,
              }
            : null
        }
        openings={(justPosted) => ({ live: live.map((o) => card(o, justPosted)), past: past.map((o) => card(o, null)) })}
        people={
          <PeopleListView
            employerName={me.name}
            people={people.map((p) => {
              const existing = sent.find((b) => b.memberId === p.memberId && b.status !== "declined");
              const worked = lastWorked(p.memberId);
              return {
                key: p.memberId,
                name: p.firstName,
                roles: p.roles,
                since: p.since,
                reference: worked && (
                  <GiveReference name={p.firstName} role={worked.title} employer={me.name} given={worked.reference} onGive={() => giveReference(worked.id)} />
                ),
                control: (
                  <BuyoutControlView
                    firstName={p.firstName}
                    status={existing?.status ?? null}
                    hired={false}
                    label="Request buyout"
                    onOffer={(amount, message) =>
                      offerBuyout({ memberId: p.memberId, openingId: null, role: cleanRole(p.roles[0]), amount: toCents(amount), message })
                    }
                  />
                ),
              };
            })}
          />
        }
        buyouts={sent.map((b) => ({
          id: b.id,
          name: b.memberName,
          role: b.role,
          amount: toDollars(b.amount),
          status: b.status,
          funded: !!b.fundedAt,
          pay: canPay && b.status === "accepted" && !b.fundedAt ? () => payBuyout(b.id) : undefined,
          withdraw: b.status === "offered" ? () => withdrawBuyout(b.id) : undefined,
        }))}
        receipts={<CompanyReceipts />}
        details={<CompanyDetails employer={me} onSave={(changes) => updateEmployer(changes)} />}
        activity={<ActivityList events={activity} limit={7} />}
        onPost={async (input) => {
          const res = (await postOpening(openingToApi(input))) as unknown as OpeningWithCounts;
          return res.opening.id;
        }}
      />
    </>
  );
}

/** One opening's line from the API, fetched when its card is opened, with the accept, resume, pass, offer-again and end-work controls. */
function RemoteLine({
  id,
  status,
  requiredCredentials,
  rotation,
  openToAnyone,
  dates,
}: {
  id: string;
  status: OpeningStatus;
  requiredCredentials: string[];
  rotation: RotationPlan | null;
  openToAnyone: boolean;
  dates: { start: string; end: string | null };
}) {
  const { data, error } = useOpeningLine(id);
  const placed = usePlaced().data;
  if (!data) return error ? <FormMessage status="error" message={errorText(error)} /> : <Skeleton className="h-28" />;
  const rows: LineRow[] = data.map((e, i) => ({
    key: e.memberId ?? `${i}`,
    // The API sends a first name once the work is offered to someone, they apply, or they are in a rotation line.
    // Their full name and how to reach them come with a yes.
    name: e.contact?.name ?? e.firstName ?? `Candidate ${i + 1}`,
    contact: e.contact ?? undefined,
    hired: placed?.some((p) => p.openingId === id && p.memberId === e.memberId && p.hired),
    skills: e.skills,
    approved: rotation ? e.approved : undefined,
    applied: e.applied,
    resume:
      e.hasResume && e.memberId ? (
        <FileButton file={{ title: e.firstName ? `${e.firstName}'s resume` : "Their resume", load: () => candidateResume(id, e.memberId!) }}>View resume</FileButton>
      ) : undefined,
    tier: e.tier,
    sameCity: e.sameCity,
    state: e.state,
    respondBy: e.respondBy,
    stintStart: e.stintStart,
    stintEnd: e.stintEnd,
  }));
  return (
    <RotationLineView
      rows={rows}
      status={status}
      requiredCredentials={requiredCredentials}
      view="employer"
      rotation={rotation}
      openToAnyone={openToAnyone}
      onPass={(reason) => passOnNext(id, reason)}
      dates={dates}
      onEndWork={(memberId, notStarted) => endWorkFor(id, memberId, notStarted)}
      onOfferAgain={() => offerAgain(id)}
      onDecide={(memberId, accept, reason) => decideCandidate(id, memberId, accept, reason)}
    />
  );
}
