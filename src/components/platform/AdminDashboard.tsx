"use client";

import { BadgeCheck, Building2, CircleCheck, DollarSign, LogOut, Plus, RefreshCw, Search, Users } from "lucide-react";
import { useMemo, useState } from "react";
import { Button } from "@/components/ui/Button";
import { cn } from "@/lib/format";
import { shortDate, timeLeft } from "@/lib/platform/format";
import { getMembership } from "@/lib/platform/membership";
import { queueCounts } from "@/lib/platform/rotation";
import { platform } from "@/lib/platform/store";
import { GROUP_LABELS, type Member, type OpeningStatus, type PlatformState } from "@/lib/platform/types";
import { ActivityFeed } from "./ActivityFeed";
import { OpeningCard } from "./OpeningCard";
import { OpeningForm } from "./OpeningForm";
import { PlatformShell } from "./PlatformShell";
import { Chip, DashboardHero, EmptyPanel, Panel, PanelTitle, StatTile, Tabs, type HeroFocus } from "./ui";

type Tab = "overview" | "openings" | "members" | "employers" | "buyouts" | "post";

export function AdminDashboard() {
  return <PlatformShell role="admin">{(state) => <Dashboard state={state} />}</PlatformShell>;
}

function Dashboard({ state }: { state: PlatformState }) {
  const [tab, setTab] = useState<Tab>("overview");
  const members = useMemo(() => new Map(state.members.map((m) => [m.id, m])), [state.members]);
  const employerNames = useMemo(() => new Map(state.employers.map((e) => [e.id, e.name])), [state.employers]);

  const open = state.openings.filter((o) => o.status === "open");
  const offers = open.reduce((n, o) => n + queueCounts(o).offered, 0);
  const revenue = state.members
    .filter((m) => m.status !== "paused")
    .reduce((sum, m) => sum + getMembership(m.plan).price, 0);

  function adminFocus(): HeroFocus {
    const toPay = state.buyouts.filter((b) => b.status === "accepted");
    if (toPay.length)
      return {
        label: "Needs you",
        icon: DollarSign,
        title: `${toPay.length} ${toPay.length === 1 ? "buyout" : "buyouts"} to pay out`,
        meta: `$${toPay.reduce((n, b) => n + b.amount, 0).toLocaleString("en-CA")} of startup money owed to members`,
        action: { label: "Open buyouts", onClick: () => setTab("buyouts") },
      };
    const empty = open.filter((o) => o.queue.every((e) => e.state !== "waiting" && e.state !== "offered"));
    if (empty.length)
      return {
        label: "Needs you",
        icon: Users,
        title: `${empty.length} ${empty.length === 1 ? "opening has" : "openings have"} nobody in line`,
        meta: "Find members with these skills, or check the requirements.",
        action: { label: "See openings", onClick: () => setTab("openings") },
      };
    return {
      label: "All moving",
      icon: CircleCheck,
      title: `${offers} offers out across ${open.length} openings`,
      meta: "Nothing needs you right now.",
    };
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
            <Button variant="light" size="sm" onClick={() => setTab("post")}>
              <Plus aria-hidden className="size-4" />
              Add an opening
            </Button>
            <Button variant="outline-light" size="sm" onClick={() => platform.signOut()}>
              <LogOut aria-hidden className="size-4" />
              Sign out
            </Button>
          </>
        }
        focus={adminFocus()}
        stats={[
          { label: "Memberships / mo", value: `$${revenue}`, hint: "sample", icon: DollarSign },
          { label: "Members", value: state.members.length, hint: `${state.members.filter((m) => m.status === "available").length} available`, icon: Users },
          { label: "Employers", value: state.employers.length, icon: Building2 },
          { label: "Rotating", value: open.length, hint: `${offers} offers out`, icon: RefreshCw },
          { label: "Filled", value: state.openings.filter((o) => o.status === "filled").length, hint: `${state.buyouts.filter((b) => b.status === "accepted" || b.status === "paid").length} hired`, icon: CircleCheck },
        ]}
      />

      <div className="mt-6">
        <Tabs<Tab>
          label="Admin sections"
          value={tab}
          onChange={setTab}
          tabs={[
            { id: "overview", label: "Overview" },
            { id: "openings", label: "Openings", count: state.openings.length },
            { id: "members", label: "Members", count: state.members.length },
            { id: "employers", label: "Employers", count: state.employers.length },
            { id: "buyouts", label: "Buyouts", count: state.buyouts.filter((b) => b.status === "accepted").length || undefined },
            { id: "post", label: "Add an opening" },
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
                    {open.map((o) => {
                      const c = queueCounts(o);
                      const offer = o.queue.find((e) => e.state === "offered");
                      return (
                        <li key={o.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 py-3.5 first:pt-0 last:pb-0">
                          <div className="min-w-0 flex-1">
                            <p className="truncate font-medium text-fg">{o.title}</p>
                            <p className="text-sm text-mute">{employerNames.get(o.employerId)}</p>
                          </div>
                          <span className="text-sm text-ink-soft tabular-nums">{c.waiting + c.offered} in line</span>
                          {offer?.respondBy ? (
                            <Chip tone="accent">Answer due {timeLeft(offer.respondBy)}</Chip>
                          ) : (
                            <Chip tone="danger">Line is empty</Chip>
                          )}
                        </li>
                      );
                    })}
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
                          value: state.members.filter((m) => m.plan === p).length,
                        }))}
                      />
                    </div>
                    <div>
                      <h3 className="mb-3 text-xs font-semibold tracking-[0.06em] text-mute uppercase">By primary field</h3>
                      <Bars
                        rows={Object.entries(
                          state.members.reduce<Record<string, number>>((acc, m) => {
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
                <ActivityFeed state={state} openings={state.openings} view="admin" limit={11} />
              </Panel>
            </div>
          </div>
        )}

        {tab === "openings" && <OpeningsList state={state} members={members} employerNames={employerNames} />}
        {tab === "members" && <MembersTable members={state.members} />}
        {tab === "buyouts" && <BuyoutsTable state={state} />}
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
                {state.employers.map((e) => (
                  <tr key={e.id}>
                    <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                      {e.name}
                    </th>
                    <td className="px-5 py-3.5 text-ink-soft">
                      {e.contact}
                      <span className="block text-xs text-mute">{e.email}</span>
                    </td>
                    <td className="px-5 py-3.5 text-ink-soft">{e.location}</td>
                    <td className="px-5 py-3.5 text-ink-soft tabular-nums">
                      {state.openings.filter((o) => o.employerId === e.id).length}
                    </td>
                    <td className="px-5 py-3.5 text-ink-soft">{shortDate(e.joined, true)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Panel>
        )}
        {tab === "post" && (
          <Panel>
            <PanelTitle>Add an opening for an employer</PanelTitle>
            <p className="-mt-2 mb-6 text-ink-soft">
              It goes live on the job board at once and the rotation starts straight away.
            </p>
            <OpeningForm
              employer={null}
              employers={state.employers}
              onCancel={() => setTab("openings")}
              onSubmit={(input) => {
                platform.postOpening(input);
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
  state,
  members,
  employerNames,
}: {
  state: PlatformState;
  members: Map<string, Member>;
  employerNames: Map<string, string>;
}) {
  const [filter, setFilter] = useState<OpeningStatus | "all">("all");
  const list = state.openings.filter((o) => filter === "all" || o.status === filter);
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
        list.map((o) => (
          <OpeningCard key={o.id} opening={o} members={members} employer={employerNames.get(o.employerId)} view="admin" />
        ))
      )}
    </div>
  );
}

function MembersTable({ members }: { members: Member[] }) {
  const [q, setQ] = useState("");
  const needle = q.trim().toLowerCase();
  const today = new Date().toLocaleDateString("en-CA");
  const list = members.filter(
    (m) =>
      !needle ||
      [m.name, m.location, ...m.skills.flatMap((s) => [s.field, s.title]), ...m.credentials.map((c) => c.name)].join(" ").toLowerCase().includes(needle),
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
          placeholder="Search by name, city, skill or certificate"
          className="w-full bg-transparent text-base text-fg placeholder:text-mute focus:outline-none"
        />
      </label>
      <Panel className="overflow-x-auto p-0 sm:p-0">
        <table className="w-full min-w-[68rem] text-left text-sm">
          <thead className="border-b border-line text-xs text-mute">
            <tr>
              {["Member", "Skills (1st, 2nd, 3rd)", "Education and certificates", "Plan", "Status", "Placements", "Private notes"].map((h) => (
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
                  {m.referredBy && (
                    <span className="mt-1 block text-xs font-normal text-ink-soft">Referred by {m.referredBy}</span>
                  )}
                </th>
                <td className="px-5 py-3.5 text-ink-soft">
                  <ol className="flex flex-col gap-0.5">
                    {m.skills.map((s, i) => (
                      <li key={i}>
                        <span className="text-mute tabular-nums">{i + 1}.</span> {s.title}{" "}
                        <span className="text-mute">({s.field}, {s.years} yr)</span>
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
                              </span>
                            )}
                          </span>
                          {c.expires && c.expires < today ? (
                            <Chip tone="danger">Expired</Chip>
                          ) : !c.proof ? (
                            <Chip tone="outline">No proof yet</Chip>
                          ) : (
                            <button
                              type="button"
                              aria-pressed={c.verified}
                              aria-label={`${c.verified ? "Checked" : "Mark as checked"}: ${c.name} for ${m.name}`}
                              onClick={() => platform.verifyCredential(m.id, c.id, !c.verified)}
                              className={cn(
                                "inline-flex h-7 items-center gap-1 rounded-full px-2.5 text-xs font-medium transition-colors",
                                c.verified
                                  ? "bg-[#e6f4ec] text-success hover:bg-[#d6ecdf]"
                                  : "border border-ink text-ink hover:bg-ink hover:text-paper",
                              )}
                            >
                              {c.verified ? <BadgeCheck aria-hidden className="size-3.5" /> : null}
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

function BuyoutsTable({ state }: { state: PlatformState }) {
  const names = new Map(state.members.map((m) => [m.id, m.name]));
  const employers = new Map(state.employers.map((e) => [e.id, e.name]));
  const paid = state.buyouts.filter((b) => b.status === "paid").reduce((n, b) => n + b.amount, 0);
  const owed = state.buyouts.filter((b) => b.status === "accepted").reduce((n, b) => n + b.amount, 0);
  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-2">
        <StatTile tone="ink" icon={DollarSign} label="Startup money paid to members" value={`$${paid.toLocaleString("en-CA")}`} />
        <StatTile icon={DollarSign} label="Waiting to be paid out" value={`$${owed.toLocaleString("en-CA")}`} hint="Accepted buyouts" />
      </div>
      <p className="text-sm text-ink-soft">
        When an employer buys out a member&apos;s contract to hire them permanently, the buyout is paid to the member as
        startup money for their new job.
      </p>
      {state.buyouts.length === 0 ? (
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
              {state.buyouts.map((b) => (
                <tr key={b.id}>
                  <th scope="row" className="px-5 py-3.5 font-medium text-fg">
                    {names.get(b.memberId) ?? "Member"}
                  </th>
                  <td className="px-5 py-3.5 text-ink-soft">
                    {employers.get(b.employerId)}
                    <span className="block text-xs text-mute">{b.role}</span>
                  </td>
                  <td className="px-5 py-3.5 font-medium text-fg tabular-nums">${b.amount.toLocaleString("en-CA")}</td>
                  <td className="px-5 py-3.5">
                    <Chip tone={b.status === "offered" ? "accent" : b.status === "declined" ? "outline" : "success"}>
                      {{ offered: "Offered", accepted: "Accepted, pay out", declined: "Declined", paid: "Paid to member" }[b.status]}
                    </Chip>
                    {b.paidAt && <span className="mt-1 block text-xs text-mute">Paid {shortDate(b.paidAt, true)}</span>}
                  </td>
                  <td className="px-5 py-3.5 text-right">
                    {b.status === "accepted" && (
                      <Button size="sm" onClick={() => platform.markBuyoutPaid(b.id)}>
                        Mark paid to member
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
