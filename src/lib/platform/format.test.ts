import { describe, expect, it } from "vitest";
import { dateRange, isFuture, shortDate, yearsText } from "./format";

describe("shortDate", () => {
  it("keeps a plain date as it is", () => {
    expect(shortDate("2026-12-19")).toBe("Dec 19");
    expect(shortDate("2027-01-01", true)).toBe("Jan 1, 2027");
  });
  it("puts an evening on its own day in Toronto, not the next one", () => {
    expect(shortDate("2026-12-26T03:38:00Z", true)).toBe("Dec 25, 2026");
    expect(shortDate("2026-12-26T14:00:00Z")).toBe("Dec 26");
  });
});

describe("yearsText", () => {
  it("does not call a beginner someone with 0 years", () => {
    expect(yearsText(0)).toBe("just starting");
    expect(yearsText(1)).toBe("1 year");
    expect(yearsText(12)).toBe("12 years");
  });
});

describe("dateRange", () => {
  it("adds the years only when they differ", () => {
    expect(dateRange("2026-12-25", "2026-12-31")).toBe("Dec 25 to Dec 31");
    expect(dateRange("2026-12-25", "2027-12-31")).toBe("Dec 25, 2026 to Dec 31, 2027");
    expect(dateRange("2026-12-25", "2026-12-25")).toBe("Dec 25");
    expect(dateRange("2026-12-25", null)).toBe("From Dec 25");
  });
});

describe("isFuture", () => {
  it("is false for the past and for nothing", () => {
    const now = Date.parse("2026-12-25T12:00:00Z");
    expect([isFuture("2026-12-26T00:00:00Z", now), isFuture("2026-12-24T00:00:00Z", now), isFuture(null, now)]).toEqual([true, false, false]);
  });
});
