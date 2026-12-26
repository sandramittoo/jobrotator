import { describe, expect, it } from "vitest";
import { issues, openingSchema } from "./schemas";
import { everyoneBy, turnsBy } from "./turns";

const role = (extra: object) => ({
  employerId: "e-1",
  title: "Line cook",
  field: "Culinary",
  kind: "temporary",
  coverReason: null,
  location: "Toronto",
  workplace: "On-site",
  hours: "full",
  start: "2026-12-26",
  end: "2026-12-26",
  pay: { amount: 20, period: "hour" },
  summary: "Cook breakfast.",
  requirements: [],
  requiredCredentials: [],
  spots: 1,
  rotation: { groupSize: 6, stintWeeks: 2 },
  ...extra,
});
const endError = (extra: object) => {
  const parsed = openingSchema.safeParse(role(extra));
  return parsed.success ? null : issues(parsed.error).end;
};

describe("the end date of a rotation", () => {
  it("has to leave room for a second person, in the API's words", () => {
    const says = "This ends before a second person could start. End it on or after Jan 9, 2027, or choose a one-off line.";
    expect(endError({})).toBe(says);
    expect(endError({ end: "2027-01-08" })).toBe(says);
    expect(endError({ end: "2027-01-09" })).toBeNull();
  });

  it("says only that the end is before the start when it is", () => {
    expect(endError({ end: "2026-12-25" })).toBe("The end date is before the start.");
  });

  it("does not hold for a one-off line, or with no end date", () => {
    expect(endError({ rotation: null })).toBeNull();
    expect(endError({ kind: "permanent", end: null })).toBeNull();
  });
});

describe("turns by the end date", () => {
  it("counts everyone who starts by then, and how long the last one gets", () => {
    expect(turnsBy("2026-12-26", "2026-12-26", 2)).toEqual({ turns: 1, lastDays: 1 });
    expect(turnsBy("2026-12-26", "2027-01-08", 2)).toEqual({ turns: 1, lastDays: 14 });
    expect(turnsBy("2026-12-26", "2027-01-09", 2)).toEqual({ turns: 2, lastDays: 1 });
    expect(turnsBy("2026-12-26", "2026-12-25", 2).turns).toBe(0);
    expect(turnsBy("", "2026-12-25", 2).turns).toBe(0);
  });

  it("covers the whole group on the day everyone is done", () => {
    const end = everyoneBy("2026-12-26", 2, 6);
    expect(end).toBe("2027-03-19");
    expect(turnsBy("2026-12-26", end, 2)).toEqual({ turns: 6, lastDays: 14 });
  });
});
