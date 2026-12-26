import { describe, expect, it } from "vitest";
import { cardFromMember, isCardToken, shortName } from "./card";
import { toE164 } from "./phone";
import { isEligible } from "./rotation";
import { seedState } from "./seed";
import { PHONE_CHECK } from "./phoneCheck";

// The same cases as PhoneNumbersTests.cs: the site and the API must agree on what counts as the same number.
describe("toE164", () => {
  it.each([
    ["416-555-0100", "+14165550100"],
    ["(416) 555-0100", "+14165550100"],
    ["416.555.0100", "+14165550100"],
    ["1 416 555 0100", "+14165550100"],
    ["+1 416 555 0100", "+14165550100"],
    ["  +44 20 7946 0958 ", "+442079460958"],
    ["+876 555 0100", "+8765550100"],
  ])("reads %s as %s", (typed, e164) => {
    expect(toE164(typed)).toBe(e164);
  });

  it.each([null, "", "call me", "555-0100", "2 416 555 0100", "+0 416 555 0100", "+1234567", "+1234567890123456"])(
    "refuses %s",
    (typed) => {
      expect(toE164(typed)).toBeNull();
    },
  );
});

describe("member card", () => {
  it("shows a first name and last initial only", () => {
    expect(shortName("Ada Lovelace")).toBe("Ada L.");
    expect(shortName("  ada   de la   cruz ")).toBe("ada C.");
    expect(shortName("Cher")).toBe("Cher");
  });

  it("accepts only 22-character URL-safe codes", () => {
    expect(isCardToken("AbC-_123456789012345678".slice(0, 22))).toBe(true);
    expect(isCardToken("short")).toBe(false);
    expect(isCardToken("AAAAAAAAAAAAAAAAAAAA..")).toBe(false);
  });

  it("carries the working profile, never contact details or private groups", () => {
    const state = seedState();
    const member = state.members[0];
    const base = state.members.flatMap((m) => m.credentials)[0];
    const card = cardFromMember({
      ...member,
      about: `Reach me at ${member.email} or 416 555 0100. Cooking from 2019 - 2024.`,
      groups: ["fair-chance"],
      placements: [
        { id: "p1", openingId: "o1", title: "Prep cook", employer: "Lumen", start: "2026-01-01", end: "2026-01-10", reference: false },
        { id: "p2", openingId: "o1", title: "Prep cook", employer: "Lumen", start: "2026-02-01", end: "2026-02-10", reference: true },
        { id: "p3", openingId: "o2", title: "Secret supper", employer: "Lumen", start: "2026-09-01", end: null, reference: false },
      ],
      credentials: [
        { ...base, id: "c1", name: "Checked", issuer: "Example College", verified: true },
        { ...base, id: "c2", name: "Unchecked", issuer: "Example College", verified: false },
      ],
    }, "2026-06-01");
    expect(card.agreementVersion).toBe(1);
    expect(card.phoneVerified).toBe(true);
    expect(card.credentials.map((c) => [c.name, c.verified])).toEqual([["Checked", true], ["Unchecked", false]]);
    expect(card.about).toBe("Reach me at [hidden] or [hidden]. Cooking from 2019 - 2024.");
    expect(card.location).toBe(member.location);
    expect(card.skills).toHaveLength(member.skills.length);
    expect(card.work).toEqual([
      { title: "Prep cook", employer: "Lumen", start: "2026-01-01", end: "2026-02-10", stints: 2, reference: true, hired: false },
    ]);
    expect([card.placements, card.references, card.daysWorked]).toEqual([2, 1, 20]);
    const text = JSON.stringify(card);
    expect(text).not.toContain(member.email);
    expect(text).not.toContain(member.phone);
    expect(text).not.toContain("fair-chance");
  });
});

describe("eligibility", () => {
  it("needs a signed agreement, and a confirmed phone only while that check is on, as the API does", () => {
    const state = seedState();
    const opening = state.openings.find((o) => o.status === "open")!;
    const member = state.members.find((m) => isEligible(m, opening));
    expect(member).toBeDefined();
    expect(isEligible({ ...member!, agreement: null }, opening)).toBe(false);
    expect(isEligible({ ...member!, phoneVerifiedAt: null }, opening)).toBe(!PHONE_CHECK);
  });
});

describe("agreement text", () => {
  it("reads a heading right above its bullets, and paragraphs across lines", async () => {
    const { parse } = await import("@/components/platform/AgreementText");
    expect(parse("Intro line one\nline two\n\n## What you agree to\n- One\n- Two\nAfter the list")).toEqual([
      { kind: "paragraph", text: "Intro line one line two" },
      { kind: "heading", text: "What you agree to" },
      { kind: "list", items: ["One", "Two"] },
      { kind: "paragraph", text: "After the list" },
    ]);
  });

  it("finds every section of the sample", async () => {
    const { parse } = await import("@/components/platform/AgreementText");
    const { SAMPLE_AGREEMENT } = await import("./agreement");
    const blocks = parse(SAMPLE_AGREEMENT.body);
    expect(blocks.filter((b) => b.kind === "heading")).toHaveLength(6);
    expect(blocks.filter((b) => b.kind === "list").flatMap((b) => (b.kind === "list" ? b.items : []))).toHaveLength(9);
  });
});
