import { describe, expect, it } from "vitest";
import type { Credential } from "./types";
import {
  adminOpeningToApi,
  credentialPlan,
  jobFromApi,
  memberPatchFromInput,
  openingToApi,
  payFromApi,
  peopleFromPlaced,
  summaryToCard,
  toCents,
  toDollars,
} from "./remoteViews";
import type { ApiCredential, ApiJob, OpeningSummary } from "./remoteTypes";

const newOpening = {
  employerId: "e1",
  title: "Front desk cover",
  field: "Customer Service" as const,
  kind: "cover" as const,
  coverReason: "Sick day" as const,
  location: "Toronto" as const,
  workplace: "On-site" as const,
  hours: "full" as const,
  start: "2026-12-18",
  end: "2026-12-18",
  pay: { amount: 24.5, period: "hour" as const },
  summary: "Cover the desk.",
  requirements: ["Friendly"],
  requiredCredentials: ["WHMIS"],
  spots: 1,
};

describe("money", () => {
  it("turns dollars into whole cents and back", () => {
    expect(toCents(24.5)).toBe(2450);
    expect(toCents(0.1 + 0.2)).toBe(30);
    expect(toDollars(150000)).toBe(1500);
  });

  it("reads API pay (cents) as dollars, and keeps volunteer roles unpaid", () => {
    expect(payFromApi({ amount: 2450, period: "hour" })).toEqual({ amount: 24.5, period: "hour" });
    expect(payFromApi(null)).toBeNull();
  });
});

describe("openings", () => {
  it("sends an employer's opening in cents, without an employer id", () => {
    const body = openingToApi(newOpening);
    expect(body).not.toHaveProperty("employerId");
    expect(body.pay).toEqual({ amount: 2450, period: "hour" });
    expect(body.title).toBe("Front desk cover");
    expect(body.requiredCredentials).toEqual(["WHMIS"]);
  });

  it("keeps the employer id for an admin post", () => {
    const body = adminOpeningToApi({ ...newOpening, pay: null });
    expect(body.employerId).toBe("e1");
    expect(body.pay).toBeNull();
  });

  it("shows an API opening with its pay in dollars", () => {
    const summary = { ...newOpening, id: "o1", pay: { amount: 2450, period: "hour" }, status: "open", posted: "2026-12-18T12:00:00Z", origin: "posted" } as unknown as OpeningSummary;
    const card = summaryToCard(summary);
    expect(card.pay).toEqual({ amount: 24.5, period: "hour" });
    expect(card.id).toBe("o1");
  });
});

describe("jobFromApi", () => {
  it("maps a job listing, salary in dollars", () => {
    const api: ApiJob = {
      id: "j1",
      title: "Cook",
      company: "Diner",
      location: "Toronto",
      workplace: "On-site",
      type: "Rotational",
      category: "Culinary",
      salary: { minCents: 2000, maxCents: 2500, period: "hour" },
      posted: "2026-12-18",
      summary: "Cook things.",
      responsibilities: [],
      requirements: ["Food Handler Certificate (required)"],
      featured: true,
    };
    expect(jobFromApi(api)).toMatchObject({ id: "j1", salary: { min: 20, max: 25, period: "hour" }, category: "Culinary" });
    expect(jobFromApi({ ...api, salary: null }).salary).toBeUndefined();
  });
});

describe("peopleFromPlaced", () => {
  it("groups placements by member, newest first, with each role once", () => {
    const placed = (memberId: string, firstName: string, title: string, start: string, end: string | null) => ({
      memberId,
      firstName,
      title,
      start,
      end,
      id: `p-${start}`,
      openingId: "o1",
      reference: false,
      hired: false,
    });
    const people = peopleFromPlaced([
      placed("m1", "Ana", "Cook", "2026-10-01", "2026-10-05"),
      placed("m2", "Bo", "Host", "2026-11-01", null),
      placed("m1", "Ana", "Line cook", "2026-12-01", "2026-12-02"),
      placed("m1", "Ana", "Cook", "2026-09-01", "2026-09-02"),
    ]);
    expect(people).toEqual([
      { memberId: "m1", firstName: "Ana", roles: ["Line cook", "Cook"], since: "2026-12-01" },
      { memberId: "m2", firstName: "Bo", roles: ["Host"], since: "2026-11-01" },
    ]);
  });
});

describe("memberPatchFromInput", () => {
  it("sends the editable profile fields only", () => {
    const patch = memberPatchFromInput({
      name: "Ana Diaz",
      email: "ana@example.com",
      phone: "416-555-0100",
      location: "Toronto",
      anyLocation: true,
      headline: "Cook",
      about: "",
      skills: [{ field: "Culinary", title: "Line cook", years: 3 }],
      credentials: [],
      kinds: ["cover"],
      hours: "either",
      availableFrom: "2026-12-18",
      groups: [],
      referredBy: "",
      plan: "student",
    });
    expect(patch).toEqual({
      name: "Ana Diaz",
      phone: "416-555-0100",
      location: "Toronto",
      anyLocation: true,
      headline: "Cook",
      about: "",
      skills: [{ field: "Culinary", title: "Line cook", years: 3 }],
      kinds: ["cover"],
      hours: "either",
      availableFrom: "2026-12-18",
      groups: [],
      referredBy: "",
    });
  });
});

describe("credentialPlan", () => {
  const saved: ApiCredential = { id: "s1", kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2024", expires: null, verified: true, proof: null };
  const asDraft = (c: ApiCredential): Credential => ({ ...c });
  const file = new File(["%PDF"], "p.pdf", { type: "application/pdf" });

  it("does nothing when nothing changed", () => {
    expect(credentialPlan([saved], [asDraft(saved)], new Map())).toEqual({ remove: [], add: [], edit: [], upload: [] });
  });

  it("removes what was taken out and adds what is new, with its file", () => {
    const fresh: Credential = { id: "c-new", kind: "degree", name: " BCom ", issuer: "York", year: "2020", expires: null, verified: false, proof: null };
    const plan = credentialPlan([saved], [fresh], new Map([["c-new", file]]));
    expect(plan.remove).toEqual(["s1"]);
    expect(plan.add).toEqual([{ body: { kind: "degree", name: "BCom", issuer: "York", year: "2020", expires: null }, file }]);
    expect(plan.upload).toEqual([]);
  });

  it("uploads a new proof for an unchanged credential", () => {
    expect(credentialPlan([saved], [asDraft(saved)], new Map([["s1", file]]))).toEqual({ remove: [], add: [], edit: [], upload: [{ id: "s1", file }] });
  });

  it("edits a changed credential in place, so its saved proof is kept", () => {
    const plan = credentialPlan([saved], [{ ...asDraft(saved), year: "2025" }], new Map());
    expect(plan.remove).toEqual([]);
    expect(plan.add).toEqual([]);
    expect(plan.edit).toEqual([{ id: "s1", body: { kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2025", expires: null } }]);
    expect(plan.upload).toEqual([]);
  });

  it("edits a changed credential and uploads the new proof picked for it", () => {
    const plan = credentialPlan([saved], [{ ...asDraft(saved), name: "WHMIS 2" }], new Map([["s1", file]]));
    expect(plan.edit.map((e) => e.id)).toEqual(["s1"]);
    expect(plan.upload).toEqual([{ id: "s1", file }]);
  });
});

it("summaryToCard has no queue", () => {
  const card = summaryToCard({ ...newOpening, id: "o1", pay: null, status: "open", posted: "2026-12-18T12:00:00Z", origin: "posted" } as unknown as OpeningSummary);
  expect(card).not.toHaveProperty("queue");
});
