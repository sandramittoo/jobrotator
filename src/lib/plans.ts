import { z } from "zod";

/**
 * Advertising packages for employers. Prices are sample values. The API
 * charges its own copy of them (PlanCatalog in Payments.cs), so change both.
 */
export const PLANS = [
  {
    id: "standard",
    name: "Standard listing",
    price: 99,
    blurb: "Your role on the job board for 30 days.",
    features: ["30 days on the board", "Applications sent to your inbox", "Edit any time"],
  },
  {
    id: "featured",
    name: "Featured listing",
    price: 249,
    blurb: "Top placement and a spot on the home page.",
    features: ["Everything in Standard", "Pinned to the top of results", "Shown on the home page"],
  },
] as const;

export type PlanId = (typeof PLANS)[number]["id"];
export const CURRENCY = "CAD";

export const checkoutSchema = z.object({
  planId: z.enum(["standard", "featured"], { error: "Choose a package." }),
});

export function getPlan(id: PlanId) {
  return PLANS.find((p) => p.id === id)!;
}
