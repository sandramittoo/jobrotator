/**
 * The rotation: who is offered an opening, in what order, and what happens
 * when someone says no.
 *
 * Pure functions with no storage or clock of their own, so the backend can
 * run exactly the same rules on the server.
 *
 * The order is fixed by rules, never by hand. For a one-off line:
 *   1. Skill match: primary skill first, then second, then third (people who
 *      only applied come after).
 *   2. People in the same city before people who would travel.
 *   3. Whoever has waited longest since their last placement.
 *   4. Whoever joined first.
 * For a rotation role, where everyone gets a turn:
 *   1. Whoever has waited longest since their last placement, or since joining.
 *   2. The earlier application to this role (people matched without applying
 *      count from when they started waiting).
 *   3. Whoever joined first.
 * The membership plan never changes anyone's place.
 *
 * A rotation role books one stint at a time, the one under way and the next
 * ahead (BOOK_AHEAD), each starting the day after the last booked one ends.
 * When a stint ends a new round starts: the person who worked it and everyone
 * who said no or was passed over go back to the line.
 */
import { nicheMatches } from "./niches";
import type { Member, Opening, QueueEntry, RotationPlan } from "./types";
import { finishedJoining } from "./phoneCheck";

/** How long someone has to answer an offer before it moves to the next person. */
export const OFFER_HOURS = 48;

const HOUR = 60 * 60 * 1000;

/**
 * The answer window fits the urgency: up to two days for work that starts
 * later, half the time left when it starts sooner, and two hours for
 * same-day cover such as a sick day.
 */
export function offerWindowHours(opening: Opening, now: Date) {
  const start = opening.rotation ? nextStintStart(opening, now) : opening.start;
  const startsIn = (Date.parse(`${start}T08:00:00`) - now.getTime()) / HOUR;
  if (startsIn <= 12) return 2;
  return Math.min(OFFER_HOURS, Math.max(4, Math.floor(startsIn / 2)));
}

/** Today in Toronto, as YYYY-MM-DD: the day the business runs on, as BusinessClock.Today. */
export function businessDay(now: Date) {
  return now.toLocaleDateString("en-CA", { timeZone: "America/Toronto" });
}

/** A YYYY-MM-DD date moved by whole days. */
export function addDays(date: string, days: number) {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

/**
 * 0, 1 or 2 when the member's first, second or third skill fits the role: its
 * field, and its niche when the role names one. A role open to anyone fits
 * everyone equally (0). Otherwise null.
 */
export function matchTier(member: Member, opening: Opening): 0 | 1 | 2 | null {
  if (opening.openToAnyone) return 0;
  const niche = opening.niche;
  const i = member.skills.findIndex(
    (s) =>
      s.field === opening.field && (!niche || nicheMatches(s.title, niche)),
  );
  return i === 0 || i === 1 || i === 2 ? i : null;
}

export function applied(member: Member, opening: Opening) {
  return (opening.applicants ?? []).some((a) => a.memberId === member.id);
}

/**
 * Whether applying would put the member in this role's line: they are not in
 * it yet, and they meet its hard requirements (certificates, hours, location,
 * start date). Being on a placement now does not stop them: the application
 * waits until they are free.
 */
export function canApply(member: Member, opening: Opening) {
  if (
    opening.status !== "open" ||
    applied(member, opening) ||
    opening.queue.some((e) => e.memberId === member.id)
  )
    return false;
  const free =
    member.status === "placed"
      ? { ...member, status: "available" as const }
      : member;
  const withApplication = {
    ...opening,
    applicants: [
      ...(opening.applicants ?? []),
      { memberId: member.id, appliedAt: "" },
    ],
  };
  return !isEligible(free, opening) && isEligible(free, withApplication);
}

function key(name: string) {
  return name.toLowerCase().replace(/[^a-z0-9]/g, "");
}

/**
 * Required certificates this member does not hold, or that expire before the
 * work starts. Names match loosely, so "Food handler cert." counts as
 * "Food Handler Certificate".
 */
export function missingCredentials(
  member: { credentials: Pick<Member["credentials"][number], "name" | "expires">[] },
  opening: Pick<Opening, "requiredCredentials" | "start">,
) {
  return opening.requiredCredentials.filter((required) => {
    const want = key(required);
    return !member.credentials.some((c) => {
      const have = key(c.name);
      const matches = have === want || have.includes(want) || want.includes(have);
      const current = !c.expires || c.expires >= opening.start;
      return have.length > 2 && matches && current;
    });
  });
}

/** Everything except certificates lines up: used to tell members which certificate would open a door. */
export function eligibleButForCredentials(member: Member, opening: Opening) {
  return (
    basicEligibility(member, opening) &&
    missingCredentials(member, opening).length > 0
  );
}

export function isEligible(member: Member, opening: Opening) {
  return (
    basicEligibility(member, opening) &&
    missingCredentials(member, opening).length === 0
  );
}

function basicEligibility(member: Member, opening: Opening) {
  if (member.status !== "available") return false;
  // Nobody is offered work before they have signed the agreement (and confirmed their phone, while that check is on).
  if (!finishedJoining(member)) return false;
  // Applying stands in for a skill match and for the kinds of work they chose; the hard requirements below still apply.
  const hasApplied = applied(member, opening);
  if (matchTier(member, opening) === null && !hasApplied) return false;
  if (!hasApplied && !member.kinds.includes(opening.kind)) return false;
  if (member.hours !== "either" && member.hours !== opening.hours) return false;
  if (member.availableFrom > opening.start) return false;
  // Unpaid roles only go to people who chose volunteering, and the
  // volunteer plan is for unpaid community roles only.
  const volunteers = member.plan === "volunteer" || member.groups.includes("volunteer");
  if (opening.pay === null && !volunteers) return false;
  if (member.plan === "volunteer" && opening.pay !== null) return false;
  const reachable =
    opening.workplace === "Remote" || member.location === opening.location || member.anyLocation;
  return reachable;
}

function waitingSince(m: Member) {
  return m.lastPlaced ?? m.joined;
}

export function compareCandidates(opening: Opening) {
  if (opening.rotation) {
    const appliedAt = (m: Member) =>
      (opening.applicants ?? []).find((x) => x.memberId === m.id)?.appliedAt ??
      waitingSince(m);
    return (a: Member, b: Member) =>
      waitingSince(a).localeCompare(waitingSince(b)) ||
      appliedAt(a).localeCompare(appliedAt(b)) ||
      a.joined.localeCompare(b.joined) ||
      a.id.localeCompare(b.id);
  }
  return (a: Member, b: Member) => {
    const tier = (matchTier(a, opening) ?? 9) - (matchTier(b, opening) ?? 9);
    if (tier) return tier;
    const city = Number(b.location === opening.location) - Number(a.location === opening.location);
    if (city) return city;
    const wait = waitingSince(a).localeCompare(waitingSince(b));
    if (wait) return wait;
    return a.joined.localeCompare(b.joined);
  };
}

/**
 * The dates the next offer on this role is for: the next stint of a rotation
 * role, or what is left of a one-off role (from today when it is already under
 * way). A null end means the work has no end date. As Queue.WorkDates.
 */
export function workDates(opening: Opening, now: Date): { from: string; to: string | null } {
  if (opening.rotation) {
    const { start, end } = nextStint(opening, opening.rotation, now);
    return { from: start, to: end };
  }
  const today = businessDay(now);
  return { from: opening.start > today ? opening.start : today, to: opening.end };
}

/** Whether two date ranges share a day; a null end runs on with no end. */
export function overlaps(aStart: string, aEnd: string | null, bStart: string, bEnd: string | null) {
  return aStart <= (bEnd ?? "9999-12-31") && bStart <= (aEnd ?? "9999-12-31");
}

/** Whether any work the member has said yes to overlaps these dates. */
export function booked(member: Member, from: string, to: string | null) {
  return member.placements.some((p) => overlaps(p.start, p.end, from, to));
}

/** Whether the member is working on this day: one of their placements covers it. */
export function workingOn(member: Member, day: string) {
  return member.placements.some((p) => overlaps(p.start, p.end, day, day));
}

/**
 * Whether this person can be offered the role: always on a one-off line, and
 * once the company accepts them on a rotation role. As Queue.Approved.
 */
export function approved(opening: Opening, memberId: string) {
  return !opening.rotation || !!opening.decisions?.some((d) => d.memberId === memberId && d.accepted);
}

/** Whether the company has said this person is not for its rotation group. */
export function turnedDown(opening: Opening, memberId: string) {
  return !!opening.rotation && !!opening.decisions?.some((d) => d.memberId === memberId && !d.accepted);
}

/** Waiting in a rotation role's line for the company to accept them or turn them down. */
export function inReview(opening: Opening, entry: QueueEntry) {
  return entry.state === "waiting" && !approved(opening, entry.memberId);
}

/**
 * Whether the company may see this person's name: it is choosing a rotation
 * group, they applied to the role themselves, or it has been offered to them.
 * Everyone else on a one-off line is "Candidate 3". As Queue.NameShown.
 */
export function nameShown(opening: Opening, entry: QueueEntry) {
  return (
    !!opening.rotation ||
    entry.offeredAt !== null ||
    !!opening.applicants?.some((a) => a.memberId === entry.memberId)
  );
}

/**
 * The company accepts someone into a rotation role's group, or turns them
 * down. Accepting puts them (back) in the line, in the usual order; turning
 * them down takes them out of it for good, and any offer they hold with it.
 * Someone with a stint booked keeps it. As Queue.Decide.
 */
export function decide(opening: Opening, memberId: string, accept: boolean, now: Date): Opening {
  const queue = opening.queue.map((e) => {
    if (e.memberId !== memberId || e.state === "accepted") return e;
    if (!accept) return { ...e, state: "skipped" as const, respondedAt: now.toISOString() };
    return e.state === "skipped"
      ? { ...e, state: "waiting" as const, offeredAt: null, respondBy: null, respondedAt: null }
      : e;
  });
  const others = (opening.decisions ?? []).filter((d) => d.memberId !== memberId);
  return advance(
    { ...opening, queue, decisions: [...others, { memberId, accepted: accept, at: now.toISOString() }] },
    now,
  );
}

/**
 * Rebuilds the line for an opening. Anyone already offered or who has
 * answered keeps their place; new matches join the waiting part of the line
 * in rule order, so nobody can be pushed ahead of an offer already made.
 * Someone who has said yes to other work is left out only when its dates
 * overlap the work this line offers next.
 */
export function buildQueue(opening: Opening, members: Member[], now: Date): QueueEntry[] {
  const byId = new Map(members.map((m) => [m.id, m]));
  const settled = opening.queue.filter((e) => e.state !== "waiting");
  const settledIds = new Set(settled.map((e) => e.memberId));
  const { from, to } = workDates(opening, now);

  const waiting = members
    .filter((m) => !settledIds.has(m.id) && !turnedDown(opening, m.id) && isEligible(m, opening) && !booked(m, from, to))
    .sort(compareCandidates(opening))
    .map<QueueEntry>((m) => ({
      memberId: m.id,
      tier: matchTier(m, opening) ?? 2,
      sameCity: m.location === opening.location,
      state: "waiting",
      offeredAt: null,
      respondBy: null,
      respondedAt: null,
    }));

  // Settled entries for members who no longer exist are dropped.
  return [...settled.filter((e) => byId.has(e.memberId)), ...waiting];
}

/**
 * Moves an opening forward: expires offers nobody answered in time, then
 * offers the next people in line until every spot has an offer or a yes.
 */
export function advance(opening: Opening, now: Date): Opening {
  if (opening.status !== "open") return opening;
  const nowIso = now.toISOString();
  let queue = opening.queue.map((e) =>
    e.state === "offered" && e.respondBy && e.respondBy < nowIso
      ? { ...e, state: "expired" as const, respondedAt: e.respondBy }
      : e,
  );
  if (opening.rotation) return advanceTurns({ ...opening, queue }, now);

  const accepted = queue.filter((e) => e.state === "accepted").length;
  if (accepted >= opening.spots) return { ...opening, queue, status: "filled" };

  let outstanding = queue.filter((e) => e.state === "offered").length;
  queue = queue.map((e) => {
    if (e.state !== "waiting" || accepted + outstanding >= opening.spots) return e;
    outstanding++;
    return {
      ...e,
      state: "offered" as const,
      offeredAt: nowIso,
      respondBy: new Date(now.getTime() + offerWindowHours(opening, now) * HOUR).toISOString(),
    };
  });

  return { ...opening, queue };
}

/** How many stints a rotation role books at once: the one under way and the next. */
export const BOOK_AHEAD = 2;

/** Offers the next stint to the first accepted person waiting, one offer at a time, while fewer than BOOK_AHEAD are booked. */
function advanceTurns(opening: Opening, now: Date): Opening {
  const today = businessDay(now);
  // Someone on their last day does not count, so whoever covers the days after it is asked today.
  const booked = opening.queue.filter(
    (e) => e.state === "accepted" && (e.stintEnd ?? "") > today,
  ).length;
  const next = nextStintStart(opening, now);
  const i = opening.queue.findIndex((e) => e.state === "waiting" && approved(opening, e.memberId));
  if (
    i < 0 ||
    booked >= BOOK_AHEAD ||
    opening.queue.some((e) => e.state === "offered") ||
    (opening.end && opening.end < next)
  )
    return opening;
  const queue = [...opening.queue];
  queue[i] = {
    ...queue[i],
    state: "offered",
    offeredAt: now.toISOString(),
    respondBy: new Date(
      now.getTime() + offerWindowHours(opening, now) * HOUR,
    ).toISOString(),
  };
  return { ...opening, queue };
}

/** The first day the next stint can start: see nextStint. */
export function nextStintStart(opening: Opening, now: Date) {
  return nextStint(opening, opening.rotation!, now).start;
}

/** The shortest gap worth offering someone. A shorter one waits for whoever is booked next. */
export const MIN_GAP_DAYS = 7;

/** The stint a yes books now. */
export function nextStint(opening: Opening, plan: RotationPlan, now: Date) {
  const stints = opening.queue.flatMap((e) =>
    e.state === "accepted" && e.stintStart && e.stintEnd ? [{ start: e.stintStart, end: e.stintEnd }] : [],
  );
  return freeStint(opening.start, opening.end, plan.stintWeeks, stints, businessDay(now));
}

/**
 * The next free dates on a rotation role: never before it starts or today, and
 * after the stints already booked, unless someone left theirs early or gave it
 * up and at least MIN_GAP_DAYS are free before the next one. Runs for the
 * plan's weeks, cut short by the next booked stint or the role's end date. As
 * Queue.NextStint.
 */
export function freeStint(
  roleStart: string,
  roleEnd: string | null,
  stintWeeks: number,
  bookedStints: { start: string; end: string }[],
  today: string,
) {
  let start = roleStart > today ? roleStart : today;
  let before: string | null = null;
  const inOrder = bookedStints.filter((b) => b.end >= start).sort((a, b) => a.start.localeCompare(b.start));
  for (const stint of inOrder) {
    if (addDays(start, MIN_GAP_DAYS) <= stint.start) {
      before = stint.start;
      break;
    }
    if (stint.end >= start) start = addDays(stint.end, 1);
  }
  let end = addDays(start, 7 * stintWeeks - 1);
  if (before && end >= before) end = addDays(before, -1);
  if (roleEnd && end > roleEnd) end = roleEnd < start ? start : roleEnd;
  return { start, end };
}

/**
 * A member leaves work they said yes to. With a last day on a rotation role
 * their stint ends then; otherwise their yes becomes a no and the place is free
 * again, which opens a filled role back up. As Queue.Leave.
 */
export function leave(opening: Opening, memberId: string, lastDay: string | null): Opening {
  return {
    ...opening,
    queue: opening.queue.map((e) =>
      e.memberId !== memberId || e.state !== "accepted"
        ? e
        : opening.rotation && lastDay
          ? { ...e, stintEnd: lastDay }
          : { ...e, state: "declined" as const, stintStart: null, stintEnd: null },
    ),
    status:
      opening.status === "filled" && (lastDay === null || opening.end === null || opening.end > lastDay)
        ? "open"
        : opening.status,
  };
}

/**
 * Starts a new round of a rotation role once a stint has ended: the person who
 * worked it goes back to the line (when they are free again), and so does
 * everyone who said no, let the offer run out or was passed over. Someone the
 * company turned down stays marked as passed over, so it can change its mind.
 */
export function endStints(opening: Opening, now: Date): Opening {
  if (!opening.rotation) return opening;
  const today = businessDay(now);
  if (
    !opening.queue.some(
      (e) => e.state === "accepted" && e.stintEnd && e.stintEnd < today,
    )
  )
    return opening;
  return {
    ...opening,
    queue: opening.queue.filter(
      (e) =>
        e.state === "waiting" ||
        e.state === "offered" ||
        (e.state === "accepted" && (e.stintEnd ?? "") >= today) ||
        (e.state === "skipped" && turnedDown(opening, e.memberId)),
    ),
  };
}

/**
 * The rotation group, in turn order: people booked for a stint (soonest
 * first), then whoever holds the offer, then the accepted people in line, up
 * to the group size.
 * Empty for a one-off line or a role that is not open.
 */
export function rotationGroup(opening: Opening, now: Date): QueueEntry[] {
  if (!opening.rotation || opening.status !== "open") return [];
  const today = businessDay(now);
  const booked = opening.queue
    .filter((e) => e.state === "accepted" && (e.stintEnd ?? "") >= today)
    .sort((a, b) => (a.stintStart ?? "").localeCompare(b.stintStart ?? ""));
  const offered = opening.queue.filter((e) => e.state === "offered");
  const waiting = opening.queue.filter((e) => e.state === "waiting" && approved(opening, e.memberId));
  return [...booked, ...offered, ...waiting].slice(
    0,
    opening.rotation.groupSize,
  );
}

/**
 * The company passes on the next person: whoever holds the offer, or else the
 * first in line (accepted, on a rotation role). They are not offered this role again this round, and the line
 * moves on. skipped is null when nobody is next.
 */
export function skipNext(
  opening: Opening,
  now: Date,
): { opening: Opening; skipped: string | null } {
  if (opening.status !== "open") return { opening, skipped: null };
  const next =
    opening.queue.find((e) => e.state === "offered") ??
    opening.queue.find((e) => e.state === "waiting" && approved(opening, e.memberId));
  if (!next) return { opening, skipped: null };
  const queue = opening.queue.map((e) =>
    e.memberId === next.memberId
      ? { ...e, state: "skipped" as const, respondedAt: now.toISOString() }
      : e,
  );
  return {
    opening: advance({ ...opening, queue }, now),
    skipped: next.memberId,
  };
}

export function respond(
  opening: Opening,
  memberId: string,
  accept: boolean,
  now: Date,
): Opening {
  // A yes to a rotation role books the next stint, worked out before this entry counts as booked.
  const stint =
    accept && opening.rotation
      ? nextStint(opening, opening.rotation, now)
      : null;
  const queue = opening.queue.map((e) =>
    e.memberId === memberId && e.state === "offered"
      ? {
          ...e,
          state: accept ? ("accepted" as const) : ("declined" as const),
          respondedAt: now.toISOString(),
          stintStart: stint?.start ?? null,
          stintEnd: stint?.end ?? null,
        }
      : e,
  );
  return advance({ ...opening, queue }, now);
}

/**
 * Where a member stands for an opening: 1 means they are next, or holding the
 * offer. Null when they are not in line, or not accepted into the group yet.
 */
export function placeInLine(opening: Opening, memberId: string) {
  if (opening.status !== "open") return null;
  const live = opening.queue.filter(
    (e) => e.state === "offered" || (e.state === "waiting" && approved(opening, e.memberId)),
  );
  const i = live.findIndex((e) => e.memberId === memberId);
  return i === -1 ? null : i + 1;
}

/**
 * The place a member is shown, and how many people it is out of. Before the
 * company has accepted them into its group it counts everyone who fits; after
 * that, only the people the work can go to. Port of Queue.Standing.
 */
export function standing(opening: Opening, memberId: string) {
  if (opening.status !== "open") return null;
  const live = opening.queue.filter((e) => e.state === "offered" || e.state === "waiting");
  const mine = live.find((e) => e.memberId === memberId);
  if (!mine) return null;
  const review = inReview(opening, mine);
  const among = review ? live : live.filter((e) => !inReview(opening, e));
  return { place: among.indexOf(mine) + 1, of: among.length, inReview: review };
}

export function queueCounts(opening: Opening) {
  const count = (s: QueueEntry["state"]) => opening.queue.filter((e) => e.state === s).length;
  return {
    waiting: count("waiting"),
    offered: count("offered"),
    accepted: count("accepted"),
    passed: count("declined") + count("expired") + count("skipped"),
    toReview: opening.queue.filter((e) => inReview(opening, e)).length,
  };
}
