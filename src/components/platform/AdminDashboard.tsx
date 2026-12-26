"use client";

import {
  BadgeCheck,
  Building2,
  CircleCheck,
  DollarSign,
  Eye,
  FileText,
  LoaderCircle,
  Megaphone,
  Plus,
  RefreshCw,
  Search,
  ShieldCheck,
  Users,
} from "lucide-react";
import { useMemo, useState, type ReactNode } from "react";
import { AdminPayments } from "@/components/payments/AdminPayments";
import { FileButton } from "@/components/files/FileButton";
import { Button } from "@/components/ui/Button";
import { FormMessage } from "@/components/ui/FormMessage";
import { Checkbox, Input, Textarea } from "@/components/ui/fields";
import { ApiFailure } from "@/lib/apiClient";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/format";
import { remoteEnabled } from "@/lib/platform";
import { shortDate, timeLeft, yearsText } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { money } from "@/lib/platform/payments";
import {
  decideCandidateAsAdmin,
  grantAdmin,
  callOffBuyout,
  markBuyoutPaid,
  markHandled,
  memberResumeAsAdmin,
  postOpeningAsAdmin,
  proofFile,
  publishAgreement,
  revokeAdmin,
  setMemberStatusAsAdmin,
  setOpeningStatusAsAdmin,
  useAdminBuyouts,
  useAdminPayments,
  useSubmissions,
  useCheckoutConfig,
  useAdminEmployers,
  useAdminMembers,
  useAdminOpenings,
  useAdminOpeningLine,
  useAdminOverview,
  useAdmins,
  useAgreement,
  verifyCredential,
} from "@/lib/platform/remote";
import { adminOpeningToApi, summaryToCard, toDollars } from "@/lib/platform/remoteViews";
import { queueCounts } from "@/lib/platform/rotation";
import { platform } from "@/lib/platform/store";
import {
  GROUP_LABELS,
  type BuyoutStatus,
  type Employer,
  type Member,
  type OpeningStatus,
  type PlatformState,
  type RotationPlan,
} from "@/lib/platform/types";
import { toast } from "@/lib/toast";
import { errorText, useSave } from "@/lib/useSave";
import { ActivityFeed, ActivityList } from "./ActivityFeed";
import { DemoRotationPanel, RemoteRotationPanel } from "./AdminRotation";
import { AgreementText } from "./AgreementText";
import { AdminMessages, needsAnswer } from "./AdminMessages";
import { CertificatesToCheck } from "./CertificatesToCheck";
import { OpeningCard, OpeningCardView } from "./OpeningCard";
import { OpeningForm } from "./OpeningForm";
import { RotationLineView, type LineRow } from "./RotationLine";
import { DashboardSkeleton, PlatformShell, RemoteShell, SignOutButton } from "./PlatformShell";
import { Chip, DashboardHero, EmptyPanel, Panel, PanelTitle, StatTile, revealTabs, Tabs, type HeroFocus } from "./ui";
import { PHONE_CHECK } from "@/lib/platform/phoneCheck";

type Tab =
  | "overview"
  | "openings"
  | "messages"
  | "members"
  | "employers"
  | "buyouts"
  | "payments"
  | "rotation"
  | "post"
  | "agreement"
  | "access";

export function AdminDashboard() {
  // Decided at build time: the API when Clerk is on, the demo store otherwise.
  if (remoteEnabled)
    return (
      <RemoteShell role="admin">
        <RemoteAdminDashboard />
      </RemoteShell>
    );
  return (
    <PlatformShell role="admin">
      {(state) => <Dashboard state={state} />}
    </PlatformShell>
  );
}

/** Demo: everything comes from the browser store. */
function Dashboard({ state }: { state: PlatformState }) {
  const members = useMemo(() => new Map(state.members.map((m) => [m.id, m])), [state.members]);
  const employerNames = useMemo(() => new Map(state.employers.map((e) => [e.id, e.name])), [state.employers]);

  const open = state.openings.filter((o) => o.status === "open");
  const offers = open.reduce((n, o) => n + queueCounts(o).offered, 0);
  const revenue = state.members
    .filter((m) => m.status !== "paused")
    .reduce((sum, m) => sum + getMembership(m.plan).price, 0);

  function adminFocus(setTab: (tab: Tab) => void): HeroFocus {
    const toPay = state.buyouts.filter((b) => b.status === "accepted");
    if (toPay.length) return payOutFocus(toPay.length, toPay.reduce((n, b) => n + b.amount, 0), setTab);
    const empty = open.filter((o) => !o.queue.some((e) => ["waiting", "offered", "accepted"].includes(e.state)));
    if (empty.length) return emptyLinesFocus(empty.length, setTab);
    return allMovingFocus(offers, open.length);
  }

  return (
    <AdminView
      stats={{
        revenue: `$${revenue}`,
        revenueHint: "sample",
        members: state.members.length,
        available: state.members.filter((m) => m.status === "available").length,
        employers: state.employers.length,
        rotating: open.length,
        offers,
        filled: state.openings.filter((o) => o.status === "filled").length,
        hired: state.buyouts.filter((b) => b.status === "accepted" || b.status === "paid").length,
        openings: state.openings.length,
        toPay: state.buyouts.filter((b) => b.status === "accepted").length,
      }}
      focus={adminFocus}
      rotating={open.map((o) => {
        const c = queueCounts(o);
        const offer = o.queue.find((e) => e.state === "offered");
        return {
          id: o.id,
          title: o.title,
          employer: employerNames.get(o.employerId) ?? "",
          inLine: c.waiting + c.offered,
          chip: offer?.respondBy ? (
            <Chip tone="accent">Answer due {timeLeft(offer.respondBy)}</Chip>
          ) : (
            <LineChip waiting={c.waiting} toReview={c.toReview} accepted={c.accepted} />
          ),
        };
      })}
      members={state.members}
      activity={<ActivityFeed state={state} openings={state.openings} view="admin" limit={11} />}
      openings={state.openings.map((o) => ({
        id: o.id,
        status: o.status,
        card: (
          <OpeningCard
            key={o.id}
            opening={o}
            members={members}
            employer={employerNames.get(o.employerId)}
            view="admin"
          />
        ),
      }))}
      membersTable={
        <MembersTable members={state.members} onVerify={(m, c, verified) => platform.verifyCredential(m, c, verified)} />
      }
      buyouts={
        <BuyoutsTable
          rows={state.buyouts.map((b) => ({
            id: b.id,
            member: members.get(b.memberId)?.name ?? "Member",
            employer: employerNames.get(b.employerId) ?? "",
            role: b.role,
            amount: b.amount,
            status: b.status,
            paidAt: b.paidAt,
          }))}
          onPaid={(id) => platform.markBuyoutPaid(id)}
        />
      }
      employers={state.employers.map((e) => ({ ...e, openings: state.openings.filter((o) => o.employerId === e.id).length }))}
      formEmployers={state.employers}
      onPost={(input) => {
        platform.postOpening(input);
      }}
      rotation={<DemoRotationPanel state={state} />}
    />
  );
}

/** What an opening with no offer out is waiting for. */
function LineChip({ waiting, toReview, accepted }: { waiting: number; toReview: number; accepted: number }) {
  if (waiting > 0 && toReview === waiting) return <Chip>Company is choosing</Chip>;
  if (waiting > 0) return <Chip>Waiting for the next turn</Chip>;
  if (accepted > 0) return <Chip tone="success">Everyone in line said yes</Chip>;
  return <Chip tone="danger">Line is empty</Chip>;
}

function payOutFocus(count: number, dollars: number, setTab: (tab: Tab) => void): HeroFocus {
  return {
    label: "Needs you",
    icon: DollarSign,
    title: `${count} ${count === 1 ? "buyout" : "buyouts"} to pay out`,
    meta: `$${dollars.toLocaleString("en-CA")} of startup money owed to members`,
    action: { label: "Open buyouts", onClick: () => setTab("buyouts") },
  };
}

function emptyLinesFocus(count: number, setTab: (tab: Tab) => void): HeroFocus {
  return {
    label: "Needs you",
    icon: Users,
    title: `${count} ${count === 1 ? "opening has" : "openings have"} nobody in line`,
    meta: "Find members with these skills, or check the requirements.",
    action: { label: "See openings", onClick: () => setTab("openings") },
  };
}

function allMovingFocus(offers: number, openings: number): HeroFocus {
  return {
    label: "All moving",
    icon: CircleCheck,
    title: `${offers} offers out across ${openings} openings`,
    meta: "Nothing needs you right now.",
  };
}

/** Only what the overview reads about each member, so both stores fit. */
type MemberSummary = Pick<Member, "plan" | "skills">;

type AdminStats = {
  revenue: string;
  revenueHint?: string;
  members: number;
  available: number;
  employers: number;
  rotating: number;
  offers: number;
  filled: number;
  hired: number;
  openings: number;
  /** Accepted buyouts waiting to be paid out. */
  toPay: number;
};

type EmployerRow = Pick<Employer, "id" | "name" | "contact" | "email" | "location" | "joined"> & { openings: number };

/**
 * The admin dashboard's layout, whichever store feeds it. The caller works
 * out the numbers and renders the opening cards and tables.
 */
function AdminView({
  stats,
  focus,
  rotating,
  members,
  activity,
  openings,
  membersTable,
  buyouts,
  employers,
  formEmployers,
  onPost,
  rotation,
  payments,
  messages,
  waitingMessages,
  access,
  agreement,
}: {
  stats: AdminStats;
  focus: (setTab: (tab: Tab) => void) => HeroFocus;
  rotating: {
    id: string;
    title: string;
    employer: string;
    inLine: number;
    chip: ReactNode;
  }[];
  members: MemberSummary[];
  activity: ReactNode;
  openings: { id: string; status: OpeningStatus; card: ReactNode }[];
  membersTable: ReactNode;
  buyouts: ReactNode;
  employers: EmployerRow[];
  formEmployers: Employer[];
  onPost: (
    input: Parameters<typeof platform.postOpening>[0],
  ) => void | Promise<unknown>;
  /** Passes companies made, with their reasons, and the niches of each field. */
  rotation: ReactNode;
  /** Every payment taken. Only with real accounts: the demo takes none. */
  payments?: ReactNode;
  /** What people sent through the site's forms, and how many wait for an answer. Only with real accounts, like payments. */
  messages?: ReactNode;
  waitingMessages?: number;
  /** The admin access panel. Only with real accounts: the demo has no one to give access to. */
  access?: ReactNode;
  /** The member agreement editor. Only with real accounts, like access. */
  agreement?: ReactNode;
}) {
  const [tab, setTab] = useState<Tab>("overview");

  /** For the shortcuts outside the tabs themselves. */
  function show(next: Tab) {
    setTab(next);
    revealTabs();
  }

  return (
    <div className="mt-5">
      <DashboardHero
        initials="JR"
        eyebrow="Admin"
        title="Job Rotator at a glance"
        subtitle="Every opening, member, employer and buyout in one place."
        actions={
          <>
            <Button variant="light" size="sm" onClick={() => show("post")}>
              <Plus aria-hidden className="size-4" />
              Add an opening
            </Button>
            <SignOutButton />
          </>
        }
        focus={focus(show)}
        stats={[
          { label: "Memberships / mo", value: stats.revenue, hint: stats.revenueHint, icon: DollarSign },
          { label: "Members", value: stats.members, hint: `${stats.available} available`, icon: Users },
          { label: "Employers", value: stats.employers, icon: Building2 },
          { label: "Rotating", value: stats.rotating, hint: `${stats.offers} offers out`, icon: RefreshCw },
          { label: "Filled", value: stats.filled, hint: `${stats.hired} hired`, icon: CircleCheck },
        ]}
      />

      <div className="mt-6">
        <Tabs<Tab>
          label="Admin sections"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: "overview", label: "Overview" },
            { id: "openings", label: "Openings", count: stats.openings },
            ...(messages ? [{ id: "messages" as const, label: "Messages", count: waitingMessages || undefined }] : []),
            { id: "members", label: "Members", count: stats.members },
            { id: "employers", label: "Employers", count: stats.employers },
            {
              id: "buyouts",
              label: "Buyouts",
              count: stats.toPay || undefined,
            },
            ...(payments ? [{ id: "payments" as const, label: "Payments" }] : []),
            { id: "rotation", label: "Passes and niches" },
            { id: "post", label: "Add an opening" },
            ...(agreement
              ? [{ id: "agreement" as const, label: "Member agreement" }]
              : []),
            ...(access
              ? [{ id: "access" as const, label: "Admin access" }]
              : []),
          ]}
        />
      </div>

      <div key={tab} className="content-in mt-6">
        {tab === "overview" && (
          <div className="flex flex-col gap-6">
            <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-[minmax(0,1fr)_24rem]">
              <div className="flex min-w-0 flex-col gap-4">
                <Panel>
                  <PanelTitle
                    action={
                      <Button size="sm" variant="outline" onClick={() => setTab("openings")}>
                        See every opening
                      </Button>
                    }
                  >
                    Rotating now
                  </PanelTitle>
                  <ul className="flex flex-col divide-y divide-line">
                    {rotating.map((o) => (
                      <li key={o.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 py-3.5 first:pt-0 last:pb-0">
                        <div className="min-w-0 flex-1">
                          <p className="truncate font-medium text-fg">{o.title}</p>
                          <p className="text-sm text-mute">{o.employer}</p>
                        </div>
                        <span className="text-sm text-ink-soft tabular-nums">{o.inLine} in line</span>
                        {o.chip}
                      </li>
                    ))}
                  </ul>
                </Panel>
                <Panel>
                  <PanelTitle>Members</PanelTitle>
                  <div className="grid gap-8 md:grid-cols-2">
                    <div>
                      <h3 className="mb-3 text-xs font-semibold tracking-[0.06em] text-mute uppercase">By plan</h3>
                      <Bars
                        rows={(["standard", "student", "senior", "volunteer"] as const).map((p) => ({
                          label: getMembership(p).name,
                          value: members.filter((m) => m.plan === p).length,
                        }))}
                      />
                    </div>
                    <div>
                      <h3 className="mb-3 text-xs font-semibold tracking-[0.06em] text-mute uppercase">By primary field</h3>
                      <Bars
                        rows={Object.entries(
                          members.reduce<Record<string, number>>((acc, m) => {
                            const f = m.skills[0]?.field;
                            if (f) acc[f] = (acc[f] ?? 0) + 1;
                            return acc;
                          }, {}),
                        )
                          .sort((a, b) => b[1] - a[1])
                          .map(([label, value]) => ({ label, value }))}
                      />
                    </div>
                  </div>
                </Panel>
              </div>
              <Panel className="p-5 sm:p-6 lg:sticky lg:top-24">
                <h2 className="mb-5 font-display text-lg font-bold tracking-[-0.02em]">Recent activity</h2>
                {activity}
              </Panel>
            </div>
          </div>
        )}

        {tab === "openings" && <OpeningsList items={openings} />}
        {tab === "members" && membersTable}
        {tab === "buyouts" && buyouts}
        {tab === "payments" && payments}
        {tab === "messages" && messages}
        {tab === "employers" && (
          <Panel className="overflow-x-auto p-0 sm:p-0">
            <table className="w-full min-w-[40rem] text-left text-sm">
              <thead className="border-b border-line text-xs text-mute">
                <tr>
                  {["Company", "Contact", "Location", "Openings", "Joined"].map((h) => (
                    <th key={h} scope="col" className="px-5 py-3 font-medium">
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-line">
                {employers.map((e) => (
                  <tr key={e.id}>
                    <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                      {e.name}
                    </th>
                    <td className="px-5 py-3.5 text-ink-soft">
                      {e.contact}
                      <span className="block text-xs text-mute">{e.email}</span>
                    </td>
                    <td className="px-5 py-3.5 text-ink-soft">{e.location}</td>
                    <td className="px-5 py-3.5 text-ink-soft tabular-nums">{e.openings}</td>
                    <td className="px-5 py-3.5 text-ink-soft">{shortDate(e.joined, true)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Panel>
        )}
        {tab === "rotation" && rotation}
        {tab === "access" && access}
        {tab === "agreement" && agreement}
        {tab === "post" && (
          <Panel>
            <PanelTitle>Add an opening for an employer</PanelTitle>
            <p className="-mt-2 mb-6 text-ink-soft">
              It goes live on the job board at once and the rotation starts straight away.
            </p>
            <OpeningForm
              employer={null}
              employers={formEmployers}
              onCancel={() => setTab("openings")}
              onSubmit={async (input) => {
                await onPost(input);
                toast(`${input.title} is live on the job board.`);
                setTab("openings");
              }}
            />
          </Panel>
        )}
      </div>
    </div>
  );
}

function Bars({ rows }: { rows: { label: string; value: number }[] }) {
  const max = Math.max(1, ...rows.map((r) => r.value));
  return (
    <ul className="flex flex-col gap-3">
      {rows.map((r) => (
        <li key={r.label} className="grid grid-cols-[7.5rem_1fr_1.5rem] items-center gap-3 text-sm">
          <span className="truncate text-ink-soft">{r.label}</span>
          <span className="h-3 overflow-hidden rounded-full bg-surface">
            <span
              className="block h-full rounded-full bg-ink transition-[width] duration-700"
              style={{ width: `${(r.value / max) * 100}%` }}
            />
          </span>
          <span className="text-right font-medium text-fg tabular-nums">{r.value}</span>
        </li>
      ))}
    </ul>
  );
}

const STATUS_FILTERS: { id: OpeningStatus | "all"; label: string }[] = [
  { id: "all", label: "All" },
  { id: "open", label: "Rotating" },
  { id: "paused", label: "Paused" },
  { id: "filled", label: "Filled" },
  { id: "closed", label: "Closed" },
];

function OpeningsList({
  items,
}: {
  items: { id: string; status: OpeningStatus; card: ReactNode }[];
}) {
  const [filter, setFilter] = useState<OpeningStatus | "all">("all");
  const list = items.filter((o) => filter === "all" || o.status === filter);
  return (
    <div className="flex flex-col gap-3">
      <div role="group" aria-label="Filter by status" className="flex flex-wrap gap-1.5">
        {STATUS_FILTERS.map((f) => (
          <button
            key={f.id}
            type="button"
            aria-pressed={filter === f.id}
            onClick={() => setFilter(f.id)}
            className={cn(
              "h-9 rounded-xl border px-3.5 text-sm font-medium transition-colors",
              filter === f.id ? "border-ink bg-ink text-paper" : "border-line text-ink-soft hover:border-ink hover:text-fg",
            )}
          >
            {f.label}
          </button>
        ))}
      </div>
      {list.length === 0 ? (
        <EmptyPanel icon={RefreshCw} title="Nothing here" />
      ) : (
        list.map((o) => o.card)
      )}
    </div>
  );
}

/** What the members table reads, so both stores fit. */
type MemberRow = Pick<
  Member,
  | "id"
  | "name"
  | "email"
  | "phone"
  | "location"
  | "anyLocation"
  | "referredBy"
  | "skills"
  | "credentials"
  | "plan"
  | "status"
  | "groups"
  | "agreement"
  | "phoneVerifiedAt"
  | "resume"
> & { placements: unknown[] };

function MembersTable({
  members,
  onVerify,
  onViewProof,
  onSetStatus,
}: {
  members: MemberRow[];
  /** API only: pause someone, or put them back in line. A company hiring them for good takes them out until this. */
  onSetStatus?: (memberId: string, status: "available" | "paused") => Promise<unknown>;
  onVerify: (memberId: string, credentialId: string, verified: boolean) => void | Promise<unknown>;
  /** API only: fetches the stored proof file. */
  onViewProof?: (credentialId: string) => Promise<Blob>;
}) {
  const [q, setQ] = useState("");
  // One at a time: `busyWith` is the row and button being saved.
  const { save, busy, busyWith, error: failure } = useSave();
  const needle = q.trim().toLowerCase();
  const today = new Date().toLocaleDateString("en-CA");
  const list = members.filter(
    (m) =>
      !needle ||
      [m.name, m.email, m.phone, m.location, ...m.skills.flatMap((s) => [s.field, s.title]), ...m.credentials.map((c) => c.name)].join(" ").toLowerCase().includes(needle),
  );

  return (
    <div className="flex flex-col gap-3">
      <label className="flex h-12 items-center gap-3 rounded-xl border border-line bg-paper px-4 focus-within:border-ink">
        <Search aria-hidden className="size-4 text-ink-soft" />
        <span className="sr-only">Search members</span>
        <input
          type="search"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          placeholder="Search by name, email, city, skill or certificate"
          className="w-full bg-transparent text-base text-fg placeholder:text-mute focus:outline-none"
        />
      </label>
      {failure && <FormMessage status="error" message={failure} />}
      <Panel className="overflow-x-auto p-0 sm:p-0">
        <table className="w-full min-w-[76rem] text-left text-sm">
          <thead className="border-b border-line text-xs text-mute">
            <tr>
              {[
                "Member",
                "Checks",
                "Skills (1st, 2nd, 3rd)",
                "Education and certificates",
                "Plan",
                "Status",
                "Placements",
                "Private notes",
              ].map((h) => (
                <th key={h} scope="col" className="px-5 py-3 font-medium">
                  {h}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {list.map((m) => (
              <tr key={m.id} className="align-top">
                <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                  {m.name}
                  <span className="block text-xs font-normal text-mute">
                    {m.location}
                    {m.anyLocation && ", will travel"}
                  </span>
                  <a href={`mailto:${m.email}`} className="mt-1 block text-xs font-normal text-ink underline-offset-4 hover:underline">
                    {m.email}
                  </a>
                  {m.phone && (
                    <a href={`tel:${m.phone.replace(/\s/g, "")}`} className="block text-xs font-normal text-ink underline-offset-4 hover:underline">
                      {m.phone}
                    </a>
                  )}
                  {m.referredBy && (
                    <span className="mt-1 block text-xs font-normal text-ink-soft">Referred by {m.referredBy}</span>
                  )}
                  {m.resume && (
                    <span className="mt-2 flex flex-wrap font-normal">
                      <FileButton file={{ title: `${m.name}'s resume`, load: () => memberResumeAsAdmin(m.id) }}>Resume</FileButton>
                    </span>
                  )}
                </th>
                <td className="px-5 py-3.5">
                  {/* What has to be done before anyone is offered work. */}
                  <span className="flex flex-col items-start gap-1.5">
                    {m.agreement ? (
                      <Chip tone="success">
                        <BadgeCheck aria-hidden className="size-3.5" />
                        Signed v{m.agreement.version}
                      </Chip>
                    ) : (
                      <Chip tone="danger">Not signed</Chip>
                    )}
                    {m.phoneVerifiedAt ? (
                      <Chip tone="success">
                        <BadgeCheck aria-hidden className="size-3.5" />
                        Phone confirmed
                      </Chip>
                    ) : (
                      PHONE_CHECK && <Chip tone="danger">Phone not confirmed</Chip>
                    )}
                  </span>
                </td>
                <td className="px-5 py-3.5 text-ink-soft">
                  <ol className="flex flex-col gap-0.5">
                    {m.skills.map((s, i) => (
                      <li key={i}>
                        <span className="text-mute tabular-nums">{i + 1}.</span>{" "}
                        {s.title}{" "}
                        <span className="text-mute">
                          ({s.field}, {yearsText(s.years)})
                        </span>
                      </li>
                    ))}
                  </ol>
                </td>
                <td className="px-5 py-3.5">
                  {m.credentials.length === 0 ? (
                    <span className="text-mute">None</span>
                  ) : (
                    <ul className="flex flex-col gap-1.5">
                      {m.credentials.map((c) => (
                        <li key={c.id} className="flex flex-wrap items-center gap-2">
                          <span className="text-fg">
                            {c.name}
                            {c.proof && (
                              <span className="block text-xs text-mute">
                                Proof: {c.proof.name}
                                {onViewProof && (
                                  <>
                                    {" · "}
                                    <FileButton
                                      file={{ title: `${c.name}, ${m.name}`, load: () => onViewProof(c.id) }}
                                      render={(open) => (
                                        <button
                                          type="button"
                                          aria-haspopup="dialog"
                                          aria-label={`View proof: ${c.name} for ${m.name}`}
                                          onClick={open}
                                          className="font-medium text-ink underline-offset-4 hover:underline"
                                        >
                                          View proof
                                        </button>
                                      )}
                                    />
                                  </>
                                )}
                              </span>
                            )}
                          </span>
                          {c.rejectedReason && <Chip tone="outline">Not accepted</Chip>}
                          {c.expires && c.expires < today ? (
                            <Chip tone="danger">Expired</Chip>
                          ) : !c.proof ? (
                            <Chip tone="outline">No proof yet</Chip>
                          ) : (
                            <button
                              type="button"
                              aria-pressed={c.verified}
                              aria-label={`${c.verified ? "Checked" : "Mark as checked"}: ${c.name} for ${m.name}`}
                              disabled={busy}
                              onClick={() =>
                                save(() => onVerify(m.id, c.id, !c.verified), {
                                  key: `check-${c.id}`,
                                  done: c.verified ? `${c.name} is no longer marked as checked.` : `${c.name} is checked for ${m.name}.`,
                                  loud: true,
                                })
                              }
                              className={cn(
                                "inline-flex h-7 items-center gap-1 rounded-full px-2.5 text-xs font-medium transition-colors",
                                c.verified
                                  ? "bg-[#e6f4ec] text-success hover:bg-[#d6ecdf]"
                                  : "border border-ink text-ink hover:bg-ink hover:text-paper",
                              )}
                            >
                              {busyWith === `check-${c.id}` ? (
                                <LoaderCircle aria-hidden className="size-3.5 animate-spin" />
                              ) : c.verified ? (
                                <BadgeCheck aria-hidden className="size-3.5" />
                              ) : null}
                              {c.verified ? "Checked" : "Check"}
                            </button>
                          )}
                        </li>
                      ))}
                    </ul>
                  )}
                </td>
                <td className="px-5 py-3.5 text-ink-soft">{getMembership(m.plan).name}</td>
                <td className="px-5 py-3.5">
                  <Chip tone={m.status === "available" || m.status === "hired" ? "success" : m.status === "placed" ? "ink" : "outline"}>
                    {{ available: "Available", placed: "Placed", paused: "Paused", hired: "Hired permanently" }[m.status]}
                  </Chip>
                  {/* A placement ends from the line or by the member, so there is nothing to press for "placed". */}
                  {onSetStatus && m.status !== "placed" && (
                    <button
                      type="button"
                      aria-label={`${m.status === "available" ? "Pause" : "Put back in line"}: ${m.name}`}
                      onClick={() => {
                        if (m.status === "available" && !window.confirm(`Pause ${m.name}? Any offer they have now passes to the next person.`)) return;
                        void save(() => onSetStatus(m.id, m.status === "available" ? "paused" : "available"), {
                          key: `status-${m.id}`,
                          done: m.status === "available" ? `${m.name} is paused.` : `${m.name} is back in line.`,
                          loud: true,
                        });
                      }}
                      disabled={busy}
                      className="mt-2 block text-xs font-medium text-ink underline-offset-4 hover:underline disabled:opacity-60"
                    >
                      {busyWith === `status-${m.id}` ? "Saving..." : m.status === "available" ? "Pause" : "Put back in line"}
                    </button>
                  )}
                </td>
                <td className="px-5 py-3.5 text-ink-soft tabular-nums">{m.placements.length}</td>
                <td className="px-5 py-3.5 text-sm text-mute">
                  {m.groups.length ? m.groups.map((g) => GROUP_LABELS[g]).join("; ") : "None"}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </Panel>
    </div>
  );
}

/** A buyout row, amount in dollars. */
type BuyoutRow = {
  id: string;
  member: string;
  employer: string;
  role: string;
  amount: number;
  status: BuyoutStatus;
  /** Whether the company has paid it through the site. Left out where it cannot: then an accepted one is ready to pay out. */
  funded?: boolean;
  paidAt: string | null;
};

function acceptedLabel(funded: boolean | undefined) {
  if (funded === undefined) return "Accepted, pay out";
  return funded ? "Company paid, pay out" : "Waiting for the company to pay";
}

function BuyoutsTable({
  rows,
  onPaid,
  onCallOff,
}: {
  rows: BuyoutRow[];
  /** API only: the member said yes and the company never paid, so it is off. */
  onCallOff?: (id: string) => Promise<unknown>;
  onPaid: (id: string) => void | Promise<unknown>;
}) {
  const { save, busy, busyWith, error: failure } = useSave();
  const paid = rows.filter((b) => b.status === "paid").reduce((n, b) => n + b.amount, 0);
  const owed = rows.filter((b) => b.status === "accepted" && b.funded !== false).reduce((n, b) => n + b.amount, 0);

  async function pay(b: BuyoutRow) {
    if (b.funded === false && !window.confirm(`${b.employer} has not paid this through the site. Mark it as paid to ${b.member} anyway?`)) return;
    await save(() => onPaid(b.id), { key: b.id, done: `$${b.amount.toLocaleString("en-CA")} is marked as paid to ${b.member}.`, loud: true });
  }

  async function callOff(b: BuyoutRow) {
    if (!window.confirm(`Call off this buyout? ${b.member} is no longer hired by ${b.employer} and goes back to their lines. We tell both of them.`)) return;
    await save(() => onCallOff!(b.id), { key: `off-${b.id}`, done: `The buyout of ${b.member} is off.`, loud: true });
  }

  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-2">
        <StatTile tone="ink" icon={DollarSign} label="Startup money paid to members" value={`$${paid.toLocaleString("en-CA")}`} />
        <StatTile icon={DollarSign} label="Waiting to be paid out" value={`$${owed.toLocaleString("en-CA")}`} hint="Accepted, and the money is in" />
      </div>
      <p className="text-sm text-ink-soft">
        When an employer buys out a member&apos;s contract to hire them permanently, the buyout is paid to the member as
        startup money for their new job.
      </p>
      {failure && <FormMessage status="error" message={failure} />}
      {rows.length === 0 ? (
        <EmptyPanel icon={DollarSign} title="No buyouts yet" />
      ) : (
        <Panel className="overflow-x-auto p-0 sm:p-0">
          <table className="w-full min-w-[52rem] text-left text-sm">
            <thead className="border-b border-line text-xs text-mute">
              <tr>
                {["Member", "Employer and role", "Buyout", "Status", ""].map((h, i) => (
                  <th key={i} scope="col" className="px-5 py-3 font-medium">
                    {h}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {rows.map((b) => (
                <tr key={b.id}>
                  <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                    {b.member}
                  </th>
                  <td className="px-5 py-3.5 text-ink-soft">
                    {b.employer}
                    <span className="block text-xs text-mute">{b.role}</span>
                  </td>
                  <td className="px-5 py-3.5 font-medium text-fg tabular-nums">${b.amount.toLocaleString("en-CA")}</td>
                  <td className="px-5 py-3.5">
                    <Chip tone={b.status === "offered" || (b.status === "accepted" && b.funded === false) ? "accent" : b.status === "declined" ? "outline" : "success"}>
                      {{ offered: "Offered", accepted: acceptedLabel(b.funded), declined: "Declined", paid: "Paid to member" }[b.status]}
                    </Chip>
                    {b.paidAt && (
                      <span className="mt-1 block text-xs text-mute">
                        Paid {shortDate(b.paidAt, true)}
                      </span>
                    )}
                  </td>
                  <td className="px-5 py-3.5 text-right">
                    {b.status === "accepted" && (
                      <Button size="sm" variant={b.funded === false ? "outline" : "primary"} busy={busyWith === b.id} disabled={busy} onClick={() => pay(b)}>
                        {busyWith === b.id ? "Saving..." : "Mark paid to member"}
                      </Button>
                    )}
                    {onCallOff && b.status === "accepted" && !b.funded && (
                      <Button size="sm" variant="ghost" className="mt-1" busy={busyWith === `off-${b.id}`} disabled={busy} aria-label={`Call off the buyout of ${b.member}`} onClick={() => callOff(b)}>
                        Call it off
                      </Button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </Panel>
      )}
    </div>
  );
}

/* ---------- on the API ---------- */

/**
 * API: every member, employer, opening and buyout, for staff. Admins see
 * full member details here; each proof file opened is recorded by the API.
 */
function RemoteAdminDashboard() {
  const overview = useAdminOverview();
  const members = useAdminMembers();
  const openings = useAdminOpenings();
  const buyouts = useAdminBuyouts();
  const employers = useAdminEmployers();
  const payments = useAdminPayments().data;
  const submissions = useSubmissions();
  const today = new Date().toLocaleDateString("en-CA");
  const checkout = useCheckoutConfig().data;
  const failed = overview.error ?? members.error ?? openings.error ?? buyouts.error ?? employers.error;

  if (!overview.data || !members.data || !openings.data || !buyouts.data || !employers.data) {
    return failed ? (
      <div className="mt-8">
        <FormMessage status="error" message={errorText(failed)} />
      </div>
    ) : (
      <DashboardSkeleton role="admin" />
    );
  }

  const all = members.data;
  const list = openings.data;
  const sent = buyouts.data;
  const open = list.filter((o) => o.opening.status === "open");
  // Where companies can pay on the site, a buyout is ready to pay out once they have.
  const funded = (b: (typeof sent)[number]) => (b.fundedAt ? true : checkout?.enabled ? false : undefined);
  const toPay = sent.filter((b) => b.status === "accepted" && funded(b) !== false);

  function adminFocus(setTab: (tab: Tab) => void): HeroFocus {
    if (toPay.length) return payOutFocus(toPay.length, toPay.reduce((n, b) => n + toDollars(b.amount), 0), setTab);
    const empty = open.filter((o) => o.counts.waiting + o.counts.offered + o.counts.accepted === 0);
    if (empty.length) return emptyLinesFocus(empty.length, setTab);
    return allMovingFocus(overview.data!.offersOut, overview.data!.openOpenings);
  }

  return (
    <>
      {failed && (
        <div className="mt-5">
          <FormMessage status="error" message={errorText(failed)} />
        </div>
      )}
      <AdminView
        stats={{
          revenue: payments ? money(payments.monthlyCents) : "...",
          revenueHint: payments ? `${payments.payingMembers} paying` : undefined,
          members: all.length,
          available: overview.data.members.available,
          employers: employers.data.length,
          rotating: overview.data.openOpenings,
          offers: overview.data.offersOut,
          filled: list.filter((o) => o.opening.status === "filled").length,
          hired: overview.data.buyouts.accepted + overview.data.buyouts.paid,
          openings: list.length,
          toPay: toPay.length,
        }}
        focus={adminFocus}
        rotating={open.map((o) => ({
          id: o.opening.id,
          title: o.opening.title,
          employer: o.employerName,
          inLine: o.counts.waiting + o.counts.offered,
          chip:
            o.counts.offered > 0 ? (
              <Chip tone="accent">Offer out</Chip>
            ) : (
              <LineChip waiting={o.counts.waiting} toReview={o.counts.toReview} accepted={o.counts.accepted} />
            ),
        }))}
        members={all}
        activity={
          <ActivityList
            limit={11}
            events={overview.data.activity.map((a) => ({ at: a.at, icon: Megaphone, tone: "bg-surface text-ink", text: a.text, detail: "" }))}
          />
        }
        openings={list.map((o) => ({
          id: o.opening.id,
          status: o.opening.status,
          card: (
            <OpeningCardView
              key={o.opening.id}
              opening={summaryToCard(o.opening)}
              counts={o.counts}
              employer={o.employerName}
              line={
                <AdminRemoteLine
                  id={o.opening.id}
                  status={o.opening.status}
                  requiredCredentials={o.opening.requiredCredentials}
                  rotation={o.opening.rotation ?? null}
                  openToAnyone={o.opening.openToAnyone}
                />
              }
              canEndWork
              onSetStatus={(status, endWork) => setOpeningStatusAsAdmin(o.opening.id, status, endWork)}
            />
          ),
        }))}
        membersTable={
          <div className="flex flex-col gap-6">
            <CertificatesToCheck
              waiting={all.flatMap((m) =>
                m.credentials
                  .filter((c) => c.proof && !c.verified && !c.rejectedReason && !(c.expires && c.expires < today))
                  .map((c) => ({
                    ...c,
                    memberId: m.id,
                    member: m.name,
                    proof: <FileButton file={{ title: `${c.name}, ${m.name}`, load: () => proofFile(c.id) }}>See the proof</FileButton>,
                  })),
              )}
              onAnswer={(c, verified, reason) => verifyCredential(c.id, verified, reason)}
            />
            <MembersTable members={all} onVerify={(_m, c, verified) => verifyCredential(c, verified)} onViewProof={(id) => proofFile(id)} onSetStatus={(id, status) => setMemberStatusAsAdmin(id, status)} />
          </div>
        }
        buyouts={
          <BuyoutsTable
            rows={sent.map((b) => ({
              id: b.id,
              member: b.memberName,
              employer: b.employerName,
              role: b.role,
              amount: toDollars(b.amount),
              status: b.status,
              funded: funded(b),
              paidAt: b.paidAt,
            }))}
            onPaid={(id) => markBuyoutPaid(id)}
            onCallOff={(id) => callOffBuyout(id)}
          />
        }
        employers={employers.data.map((e) => ({ ...e, openings: list.filter((o) => o.employerId === e.id).length }))}
        formEmployers={employers.data}
        onPost={(input) => postOpeningAsAdmin(adminOpeningToApi(input))}
        rotation={<RemoteRotationPanel />}
        payments={<AdminPayments />}
        messages={
          submissions.data ? (
            <AdminMessages messages={submissions.data} onHandled={(id, handled) => markHandled(id, handled)} />
          ) : submissions.error ? (
            <FormMessage status="error" message={errorText(submissions.error)} />
          ) : (
            <Skeleton className="h-40" />
          )
        }
        waitingMessages={submissions.data?.filter(needsAnswer).length}
        access={<AdminAccessPanel />}
        agreement={<AgreementPanel members={all.length} />}
      />
    </>
  );
}

/** Sandra can make someone an admin herself, without asking for a command to be run. */
function AdminAccessPanel() {
  const [email, setEmail] = useState("");
  const [state, setState] = useState<{
    status: "idle" | "loading" | "error";
    message: string;
    field?: string;
  }>({
    status: "idle",
    message: "",
  });

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setState({ status: "loading", message: "" });
    try {
      const res = await grantAdmin(email.trim());
      setState({ status: "idle", message: "" });
      toast(`${res.email} is now an admin. They see the admin view next time they sign in.`);
      setEmail("");
    } catch (err) {
      const field = err instanceof ApiFailure ? err.errors?.email : undefined;
      setState({ status: "error", message: field ? "" : errorText(err), field });
    }
  }

  return (
    <Panel>
      <PanelTitle>Give someone admin access</PanelTitle>
      <p className="-mt-2 mb-6 max-w-xl text-ink-soft">
        Admins see every member, employer, opening and buyout, including private details. Ask the person to sign up
        first, then enter the email they used. People with a member or company account cannot also be admins.
      </p>
      <form onSubmit={submit} className="flex max-w-xl flex-col gap-4" noValidate>
        <Input
          label="Their email"
          type="email"
          autoComplete="off"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={state.field}
          required
        />
        <div>
          <Button type="submit" busy={state.status === "loading"} disabled={!email.trim()}>
            <ShieldCheck aria-hidden className="size-4" />
            {state.status === "loading" ? "Giving access..." : "Make admin"}
          </Button>
        </div>
        <FormMessage status={state.status === "error" ? "error" : "idle"} message={state.message} />
      </form>
      <AdminList />
    </Panel>
  );
}

/** Who has admin access, and a way to take it away. Access ends at once; nobody can remove themselves. */
function AdminList() {
  const admins = useAdmins();
  const [removing, setRemoving] = useState<string | null>(null);
  const { save, busy, error: failure } = useSave();

  async function remove(clerkId: string, who: string) {
    if (await save(() => revokeAdmin(clerkId), { done: `${who} is no longer an admin.` })) setRemoving(null);
  }

  return (
    <div className="mt-8 max-w-xl border-t border-line pt-6">
      <h3 className="font-display text-lg font-bold tracking-[-0.02em] text-fg">
        People with admin access
      </h3>
      {!admins.data ? (
        admins.error ? (
          <FormMessage status="error" message={errorText(admins.error)} />
        ) : (
          <Skeleton className="mt-3 h-24" />
        )
      ) : (
        <ul className="mt-3 flex flex-col divide-y divide-line">
          {admins.data.map((a) => (
            <li
              key={a.clerkId}
              className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3"
            >
              <div className="min-w-0 flex-1">
                <p className="truncate font-medium text-fg">
                  {a.email ?? "Email not available"}
                  {a.you && (
                    <span className="ml-2 text-sm font-normal text-mute">
                      (you)
                    </span>
                  )}
                </p>
                <p className="text-sm text-mute">
                  Admin since {shortDate(a.since, true)}
                </p>
              </div>
              {!a.you &&
                (removing === a.clerkId ? (
                  <span className="flex items-center gap-2">
                    <Button
                      size="sm"
                      onClick={() => remove(a.clerkId, a.email ?? "That person")}
                      busy={busy}
                    >
                      {busy ? "Removing..." : "Yes, remove"}
                    </Button>
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => setRemoving(null)}
                      disabled={busy}
                    >
                      Cancel
                    </Button>
                  </span>
                ) : (
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => setRemoving(a.clerkId)}
                  >
                    Remove access
                  </Button>
                ))}
            </li>
          ))}
        </ul>
      )}
      {failure && <FormMessage status="error" message={failure} />}
      <p className="mt-3 text-sm text-mute">
        Removing access takes effect immediately. You cannot remove your own
        access.
      </p>
    </div>
  );
}

/**
 * Sandra publishes the member agreement here: the sample until the real one
 * replaces it. Every version is kept. A real change asks everyone to sign
 * again; a wording fix keeps signatures.
 */
function AgreementPanel({ members }: { members: number }) {
  const current = useAgreement();
  const [title, setTitle] = useState<string | null>(null);
  const [body, setBody] = useState<string | null>(null);
  const [everyone, setEveryone] = useState(true);
  const [preview, setPreview] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [state, setState] = useState<{
    status: "idle" | "loading" | "success" | "error";
    message: string;
    errors?: Record<string, string>;
  }>({
    status: "idle",
    message: "",
  });

  if (!current.data)
    return current.error ? (
      <FormMessage status="error" message={errorText(current.error)} />
    ) : (
      <Skeleton className="h-96" />
    );

  const live = current.data;
  const draftTitle = title ?? live.title;
  const draftBody = body ?? live.body;
  const changed =
    draftTitle.trim() !== live.title || draftBody.trim() !== live.body;

  async function publish() {
    setState({ status: "loading", message: "" });
    try {
      const res = await publishAgreement({
        title: draftTitle.trim(),
        body: draftBody.trim(),
        everyoneSignsAgain: everyone,
      });
      setTitle(null);
      setBody(null);
      setConfirming(false);
      toast(`Version ${res.agreement.version} of the agreement is live.`);
      setState({
        status: "success",
        message: everyone
          ? `Version ${res.agreement.version} is live. Members are asked to sign it, and cannot say yes to an offer until they do.`
          : `Version ${res.agreement.version} is live. Signatures on earlier versions still count.`,
      });
    } catch (e) {
      setConfirming(false);
      setState({
        status: "error",
        message: errorText(e),
        errors: e instanceof ApiFailure ? e.errors : undefined,
      });
    }
  }

  return (
    <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_22rem]">
      <Panel>
        <PanelTitle
          action={
            <Button
              size="sm"
              variant="outline"
              onClick={() => setPreview((p) => !p)}
            >
              {preview ? (
                <FileText aria-hidden className="size-4" />
              ) : (
                <Eye aria-hidden className="size-4" />
              )}
              {preview ? "Edit" : "Preview"}
            </Button>
          }
        >
          Member agreement
        </PanelTitle>
        <p className="-mt-2 mb-6 max-w-2xl text-ink-soft">
          Members sign this right after they join, by typing their full name.
          Live now: version {live.version}, published{" "}
          {shortDate(live.publishedAt, true)}.
        </p>
        {live.version === 1 && (
          <div className="mb-6">
            <FormMessage
              status="error"
              message="This is still the sample agreement. Replace it with your real member agreement before members rely on it."
            />
          </div>
        )}
        {preview ? (
          <div className="rounded-xl border border-line bg-surface/50 p-5 sm:p-6">
            <p className="mb-4 font-display text-xl font-bold tracking-[-0.03em] text-fg">
              {draftTitle}
            </p>
            <AgreementText body={draftBody} />
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            <Input
              label="Title"
              value={draftTitle}
              onChange={(e) => setTitle(e.target.value)}
              maxLength={120}
              error={state.errors?.title}
            />
            <Textarea
              label="Agreement text"
              rows={20}
              value={draftBody}
              onChange={(e) => setBody(e.target.value)}
              hint="Start a heading with ## and a bullet point with -. Leave a blank line between paragraphs."
              error={state.errors?.body}
              className="font-mono text-sm leading-relaxed"
            />
          </div>
        )}
      </Panel>

      <aside className="flex flex-col gap-4 lg:sticky lg:top-24">
        <Panel>
          <h3 className="font-display text-lg font-bold tracking-[-0.02em] text-fg">
            Publish version {live.version + 1}
          </h3>
          <Checkbox
            className="mt-4"
            checked={everyone}
            onChange={(e) => setEveryone(e.target.checked)}
            label={
              <>
                <strong className="font-semibold text-fg">
                  Everyone signs again.
                </strong>{" "}
                Use this for a real change. Until they sign, members cannot say
                yes to an offer or join new lines. Untick it only for a typo or
                wording fix.
              </>
            }
          />
          {confirming ? (
            <div className="mt-5 rounded-xl bg-surface p-4 text-sm">
              <p className="text-fg">
                {everyone
                  ? `All ${members} ${members === 1 ? "member" : "members"} will be asked to sign version ${live.version + 1}. Publish it?`
                  : `Publish version ${live.version + 1} and keep everyone's signature?`}
              </p>
              <div className="mt-3 flex gap-2">
                <Button
                  size="sm"
                  onClick={publish}
                  busy={state.status === "loading"}
                >
                  {state.status === "loading"
                    ? "Publishing..."
                    : "Yes, publish"}
                </Button>
                <Button
                  size="sm"
                  variant="ghost"
                  onClick={() => setConfirming(false)}
                  disabled={state.status === "loading"}
                >
                  Cancel
                </Button>
              </div>
            </div>
          ) : (
            <Button
              className="mt-5 w-full"
              onClick={() => setConfirming(true)}
              disabled={!changed}
            >
              Publish version {live.version + 1}
            </Button>
          )}
          {!changed && !confirming && (
            <p className="mt-2 text-xs text-mute">
              Change the title or text to publish a new version.
            </p>
          )}
          <div className="mt-4">
            <FormMessage
              status={
                state.status === "loading" || state.status === "idle"
                  ? "idle"
                  : state.status
              }
              message={state.message}
            />
          </div>
        </Panel>
        <p className="px-1 text-sm text-mute">
          Every version stays on record with who signed it and when. Members can
          read the version they signed from their profile.
        </p>
      </aside>
    </div>
  );
}

/** An opening's line with full names, fetched only once its card is opened. */
function AdminRemoteLine({
  id,
  status,
  requiredCredentials,
  rotation,
  openToAnyone,
}: {
  id: string;
  status: OpeningStatus;
  requiredCredentials: string[];
  rotation: RotationPlan | null;
  openToAnyone: boolean;
}) {
  const { data, error } = useAdminOpeningLine(id);
  if (!data)
    return error ? (
      <FormMessage status="error" message={errorText(error)} />
    ) : (
      <Skeleton className="h-28" />
    );
  const rows: LineRow[] = data.map((e) => ({
    key: e.memberId,
    name: e.name,
    tier: e.tier,
    sameCity: e.sameCity,
    state: e.state,
    respondBy: e.respondBy,
    // A booked stint of a rotation role carries its dates, shown and ordered by the line itself.
    stintStart: e.stintStart,
    stintEnd: e.stintEnd,
    approved: rotation ? e.approved : undefined,
    resume: e.hasResume ? <FileButton file={{ title: `${e.name}'s resume`, load: () => memberResumeAsAdmin(e.memberId) }}>View resume</FileButton> : undefined,
  }));
  return (
    <RotationLineView
      rows={rows}
      status={status}
      requiredCredentials={requiredCredentials}
      view="admin"
      rotation={rotation}
      openToAnyone={openToAnyone}
      onDecide={(memberId, accept, reason) => decideCandidateAsAdmin(id, memberId, accept, reason)}
    />
  );
}
