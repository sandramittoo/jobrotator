import { describe, expect, it } from "vitest";
import { nicheMatches } from "./niches";
import {
  addDays,
  advance,
  buildQueue,
  businessDay,
  canApply,
  endStints,
  isEligible,
  matchTier,
  respond,
  rotationGroup,
  skipNext,
} from "./rotation";
import type { Member, Opening } from "./types";

// The same cases as api/tests/JobRotator.Tests/Rotation/RotationGroupTests.cs: the two engines must agree.

const NOW = new Date("2026-12-17T15:00:00Z");
const TODAY = businessDay(NOW);

function person(n: number, extra: Partial<Member> = {}): Member {
  return {
    id: `m-${n}`,
    name: `Person ${n}`,
    email: `p${n}@example.test`,
    phone: "416-555-0100",
    location: "Toronto",
    anyLocation: false,
    headline: "Line cook",
    about: "",
    skills: [{ field: "Culinary", title: "Line cook", years: 5 }],
    credentials: [],
    kinds: ["temporary"],
    hours: "either",
    availableFrom: TODAY,
    groups: [],
    referredBy: "",
    plan: "standard",
    status: "available",
    joined: new Date(NOW.getTime() - (100 - n) * 86_400_000).toISOString(),
    lastPlaced: null,
    placements: [],
    agreement: { version: 1, signedName: `Person ${n}`, signedAt: NOW.toISOString() },
    phoneVerifiedAt: NOW.toISOString(),
    ...extra,
  };
}

function role(extra: Partial<Opening> = {}): Opening {
  return {
    id: "o-1",
    employerId: "e-1",
    title: "Kitchen rotation",
    field: "Culinary",
    kind: "temporary",
    coverReason: null,
    location: "Toronto",
    workplace: "On-site",
    hours: "full",
    start: addDays(TODAY, 7),
    end: addDays(TODAY, 365),
    pay: { amount: 20, period: "hour" },
    summary: "",
    requirements: [],
    requiredCredentials: [],
    spots: 1,
    status: "open",
    posted: NOW.toISOString(),
    origin: "posted",
    queue: [],
    rotation: { groupSize: 5, stintWeeks: 2 },
    ...extra,
  };
}

function booking(start: string, end: string | null) {
  return { id: `p-${start}`, openingId: "o-elsewhere", title: "Other work", employer: "Elsewhere", start, end, reference: false };
}

describe("booked work", () => {
  it("keeps someone booked for later in lines whose dates do not overlap their booking", () => {
    // Booked for days 20 to 33 elsewhere, and still free before that.
    const busy = person(1, { lastPlaced: new Date(NOW.getTime() - 30 * 86_400_000).toISOString(), placements: [booking(addDays(TODAY, 20), addDays(TODAY, 33))] });
    const free = person(2, { lastPlaced: new Date(NOW.getTime() - 10 * 86_400_000).toISOString() });
    const oneOff = (start: number, days: number) =>
      role({ rotation: undefined, start: addDays(TODAY, start), end: addDays(TODAY, start + days - 1) });

    expect(buildQueue(oneOff(1, 3), [busy, free], NOW).map((e) => e.memberId)).toEqual([busy.id, free.id]);
    expect(buildQueue(oneOff(25, 3), [busy, free], NOW).map((e) => e.memberId)).toEqual([free.id]);
    const open = role({ rotation: undefined, start: addDays(TODAY, 1), end: null });
    expect(buildQueue(open, [busy, free], NOW).map((e) => e.memberId)).toEqual([free.id]);
    const past = person(3, { placements: [booking(addDays(TODAY, -20), addDays(TODAY, -5))] });
    expect(buildQueue(oneOff(1, 3), [past], NOW).map((e) => e.memberId)).toContain(past.id);
  });

  it("leaves someone booked during the next stint out of a rotation line until it no longer clashes", () => {
    const busy = person(1, { placements: [booking(addDays(TODAY, 10), addDays(TODAY, 12))] });
    const free = person(2);
    expect(buildQueue(role(), [busy, free], NOW).map((e) => e.memberId)).toEqual([free.id]);

    const first = {
      memberId: free.id, tier: 0 as const, sameCity: true, state: "accepted" as const, offeredAt: null, respondBy: null,
      respondedAt: NOW.toISOString(), stintStart: addDays(TODAY, 7), stintEnd: addDays(TODAY, 20),
    };
    const line = buildQueue(role({ queue: [first] }), [busy, free], NOW);
    expect(line.some((e) => e.memberId === busy.id && e.state === "waiting")).toBe(true);
  });
});

function run(opening: Opening, members: Member[], now: Date) {
  const round = endStints(opening, now);
  return advance({ ...round, queue: buildQueue(round, members, now) }, now);
}

const offered = (o: Opening) => o.queue.find((e) => e.state === "offered")!.memberId;

describe("niches", () => {
  it.each([
    ["Pastry chef", "Pastry", true],
    ["Line Cook", "Line cook", true],
    ["Cook", "Line cook", true],
    ["Dishwasher", "Pastry", false],
    ["IT", "IT support", false],
  ])("%s counts as %s: %s", (title, niche, matches) => {
    expect(nicheMatches(title, niche)).toBe(matches);
  });

  it("a niche role only matches that niche, and open to anyone matches everyone", () => {
    const cook = person(1);
    const tech = person(2, { skills: [{ field: "Tech", title: "Help desk", years: 2 }] });
    expect(matchTier(cook, role({ niche: "Line cook" }))).toBe(0);
    expect(matchTier(cook, role({ niche: "Pastry" }))).toBeNull();
    expect(matchTier(tech, role({ openToAnyone: true }))).toBe(0);
    expect(isEligible(tech, role({ openToAnyone: true }))).toBe(true);
  });
});

describe("applying", () => {
  it("opens a role outside the niche but not its hard requirements", () => {
    const cook = person(1, { kinds: ["cover"] });
    const pastry = role({ niche: "Pastry", rotation: null });
    expect(isEligible(cook, pastry)).toBe(false);
    expect(canApply(cook, pastry)).toBe(true);
    const withApplication = { ...pastry, applicants: [{ memberId: cook.id, appliedAt: NOW.toISOString() }] };
    expect(isEligible(cook, withApplication)).toBe(true);
    expect(canApply(cook, withApplication)).toBe(false);
    expect(canApply({ ...cook, location: "Ottawa" }, pastry)).toBe(false);
    expect(canApply(cook, { ...pastry, requiredCredentials: ["Food handler"] })).toBe(false);
    expect(canApply({ ...cook, status: "placed" }, pastry)).toBe(true);
  });
});

describe("rotation roles", () => {
  it("go by longest wait, not by skill or city", () => {
    const secondSkill = person(1, {
      skills: [
        { field: "Tech", title: "Help desk", years: 1 },
        { field: "Culinary", title: "Line cook", years: 1 },
      ],
      location: "Ottawa",
      anyLocation: true,
      lastPlaced: new Date(NOW.getTime() - 200 * 86_400_000).toISOString(),
    });
    const primary = person(2, { lastPlaced: new Date(NOW.getTime() - 10 * 86_400_000).toISOString() });
    const neverPlaced = person(3);
    expect(buildQueue(role(), [primary, neverPlaced, secondSkill], NOW).map((e) => e.memberId)).toEqual([
      secondSkill.id,
      neverPlaced.id,
      primary.id,
    ]);
  });

  it("break a tie in waiting time with the earlier application", () => {
    const joined = NOW.toISOString();
    const a = person(1, { joined });
    const b = person(2, { joined });
    const opening = role({
      applicants: [
        { memberId: b.id, appliedAt: "2026-10-01T00:00:00.000Z" },
        { memberId: a.id, appliedAt: "2026-12-01T00:00:00.000Z" },
      ],
    });
    expect(buildQueue(opening, [a, b], NOW).map((e) => e.memberId)).toEqual([b.id, a.id]);
  });

  it("offer stints one at a time and book them back to back, two ahead", () => {
    const people = [1, 2, 3, 4, 5, 6].map((n) => person(n));
    let opening = run(role(), people, NOW);
    expect(opening.queue.filter((e) => e.state === "offered")).toHaveLength(1);

    const first = offered(opening);
    opening = respond(opening, first, true, NOW);
    const booked = opening.queue.find((e) => e.memberId === first)!;
    expect([booked.stintStart, booked.stintEnd]).toEqual([addDays(TODAY, 7), addDays(TODAY, 20)]);
    expect(opening.status).toBe("open");

    const second = offered(opening);
    opening = respond(opening, second, true, NOW);
    const next = opening.queue.find((e) => e.memberId === second)!;
    expect([next.stintStart, next.stintEnd]).toEqual([addDays(TODAY, 21), addDays(TODAY, 34)]);
    expect(opening.queue.some((e) => e.state === "offered")).toBe(false);
  });

  it("cut the last stint short at the role's end and start none after it", () => {
    let opening = run(role({ end: addDays(TODAY, 10) }), [1, 2, 3].map((n) => person(n)), NOW);
    const first = offered(opening);
    opening = respond(opening, first, true, NOW);
    expect(opening.queue.find((e) => e.memberId === first)!.stintEnd).toBe(addDays(TODAY, 10));
    expect(opening.queue.some((e) => e.state === "offered")).toBe(false);
  });

  it("start a new round when a stint ends, so people who said no get another turn", () => {
    const people = [1, 2, 3, 4].map((n) => person(n));
    let opening = run(role(), people, NOW);
    const no = offered(opening);
    opening = respond(opening, no, false, NOW);
    const worker = offered(opening);
    opening = respond(opening, worker, true, NOW);
    const end = opening.queue.find((e) => e.memberId === worker)!.stintEnd!;

    const days = (Date.parse(`${end}T00:00:00Z`) - Date.parse(`${TODAY}T00:00:00Z`)) / 86_400_000 + 1;
    const after = new Date(NOW.getTime() + days * 86_400_000);
    const free = people.map((p) => (p.id === worker ? { ...p, lastPlaced: NOW.toISOString() } : p));
    opening = run(opening, free, after);

    expect(opening.queue.some((e) => e.state === "declined")).toBe(false);
    expect(opening.queue.some((e) => e.memberId === no && (e.state === "waiting" || e.state === "offered"))).toBe(true);
    expect(opening.queue.at(-1)!.memberId).toBe(worker);
  });

  it("make a group of the booked stints, then the offer, then the line, up to its size", () => {
    let opening = run(role(), [1, 2, 3, 4, 5, 6, 7, 8].map((n) => person(n)), NOW);
    const first = offered(opening);
    opening = respond(opening, first, true, NOW);
    const group = rotationGroup(opening, NOW);
    expect(group).toHaveLength(5);
    expect(group[0].memberId).toBe(first);
    expect(group[1].state).toBe("offered");
    expect(rotationGroup(role({ rotation: null }), NOW)).toEqual([]);
  });

  it("let a company pass on the person holding the offer, and offer the next", () => {
    const opening = run(role(), [1, 2, 3].map((n) => person(n)), NOW);
    const next = offered(opening);
    const { opening: after, skipped } = skipNext(opening, NOW);
    expect(skipped).toBe(next);
    expect(after.queue.find((e) => e.memberId === next)!.state).toBe("skipped");
    expect(offered(after)).not.toBe(next);
    expect(skipNext({ ...opening, queue: [] }, NOW).skipped).toBeNull();
  });

  it("time the answer window from the stint, not the role's start", () => {
    let opening = run(role({ start: TODAY }), [1, 2, 3].map((n) => person(n)), NOW);
    opening = respond(opening, offered(opening), true, NOW);
    const offer = opening.queue.find((e) => e.state === "offered")!;
    expect(offer.respondBy).toBe(new Date(NOW.getTime() + 48 * 3_600_000).toISOString());
  });
});
