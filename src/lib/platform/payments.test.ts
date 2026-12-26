import { describe, expect, it } from "vitest";
import { money, paidMessage, paymentLabel, type CheckoutResult } from "./payments";

describe("money", () => {
  it("shows cents only when there are some", () => {
    expect([money(1000), money(1050), money(150_000)]).toEqual(["$10", "$10.50", "$1,500"]);
  });
});

describe("paymentLabel", () => {
  it("names each kind the way the site sells it", () => {
    expect(paymentLabel("membership", "student")).toBe("Student membership");
    expect(paymentLabel("advert", "featured")).toBe("Featured listing");
    expect(paymentLabel("buyout", "buyout")).toBe("Contract buyout");
  });
  it("does not guess a plan it does not know", () => {
    expect(paymentLabel("membership", "gold")).toBe("Membership");
    expect(paymentLabel("advert", "")).toBe("Advert");
  });
});

describe("paidMessage", () => {
  const paid: CheckoutResult = { paid: true, amountCents: 24900, currency: "CAD", kind: "advert", forOpening: true, testMode: false };
  it("says what the buyer has now", () => {
    expect(paidMessage(paid)).toBe("Paid: $249 CAD. Your opening is featured for 30 days.");
    expect(paidMessage({ ...paid, forOpening: false })).toContain("We will email you");
    expect(paidMessage({ ...paid, kind: "membership", amountCents: 1000 })).toContain("Your membership is paid: $10 CAD.");
    expect(paidMessage({ ...paid, kind: "buyout" })).toContain("Buyout paid");
    expect(paidMessage({ ...paid, kind: null })).toBe("Payment confirmed: $249 CAD.");
  });
  it("says so when it was only a test, and never otherwise", () => {
    expect(paidMessage({ ...paid, testMode: true })).toContain("no real money moved");
    expect(paidMessage(paid)).not.toContain("test");
  });
});
