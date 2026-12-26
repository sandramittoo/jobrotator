import { getPlan, PLANS } from "@/lib/plans";
import { getMembership, MEMBERSHIPS } from "./membership";

/** Cents as people read them: "$10", "$1,500" or "$10.50". */
export function money(cents: number) {
  return `$${(cents / 100).toLocaleString("en-CA", { minimumFractionDigits: cents % 100 === 0 ? 0 : 2, maximumFractionDigits: 2 })}`;
}

/** What a payment was for, in the words the site sells it with. */
export function paymentLabel(kind: string, planId: string) {
  if (kind === "buyout") return "Contract buyout";
  if (kind === "membership") {
    const plan = MEMBERSHIPS.find((m) => m.id === planId);
    return plan ? `${getMembership(plan.id).name} membership` : "Membership";
  }
  const advert = PLANS.find((p) => p.id === planId);
  return advert ? getPlan(advert.id).name : "Advert";
}

/** What GET /v1/checkout/sessions/{id} says about a payment someone just came back from. */
export type CheckoutResult = {
  paid: boolean;
  amountCents: number;
  currency: string;
  kind: string | null;
  /** An advert for an opening already on the board, rather than one our team sets up. */
  forOpening: boolean;
  testMode: boolean;
};

/** The one line shown when someone comes back from paying: what they have now, and what happens next. */
export function paidMessage(r: CheckoutResult) {
  const amount = `${money(r.amountCents)} ${r.currency}`;
  const next =
    r.kind === "membership"
      ? `Your membership is paid: ${amount}. You will find the receipt under Membership.`
      : r.kind === "buyout"
        ? `Buyout paid: ${amount}. We pass every dollar on to them.`
        : r.kind === "advert" && r.forOpening
          ? `Paid: ${amount}. Your opening is featured for 30 days.`
          : r.kind === "advert"
            ? `Paid: ${amount}. We will email you to set up your listing.`
            : `Payment confirmed: ${amount}.`;
  return r.testMode ? `${next} This was a test, so no real money moved.` : next;
}
