/**
 * Writes the demo's sample people, companies, openings and buyouts as JSON for the API's `seed` command:
 *   npx tsx scripts/export-seed.ts > seed.json
 *
 * Differences from the demo state, all on purpose:
 *  - ids become deterministic UUIDs (v5 under SEED_NAMESPACE), so a re-run of the seed finds the same rows;
 *  - money is integer cents (the demo holds dollars);
 *  - openings carry no line: the API builds lines itself when the seed finishes;
 *  - credentials carry no proof file, because the sample files do not exist.
 */
import { createHash } from "node:crypto";
import { seedState } from "../src/lib/platform/seed";

/** Fixed forever: changing it gives every sample row a new id. */
const SEED_NAMESPACE = "5d0f3a5e-8c1b-4f7e-9a62-3b7d1e0c4a11";

function uuidV5(name: string): string {
  const ns = Buffer.from(SEED_NAMESPACE.replace(/-/g, ""), "hex");
  const hash = createHash("sha1").update(ns).update(name).digest();
  hash[6] = (hash[6] & 0x0f) | 0x50;
  hash[8] = (hash[8] & 0x3f) | 0x80;
  const hex = hash.subarray(0, 16).toString("hex");
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

const id = (kind: string, key: string) => uuidV5(`${kind}:${key}`);
const cents = (dollars: number) => Math.round(dollars * 100);

const state = seedState();
const openingIds = new Set(state.openings.map((o) => o.id));

const members = state.members.map((m) => ({
  ...m,
  id: id("member", m.id),
  credentials: m.credentials.map((c) => ({ ...c, id: id("credential", `${m.id}:${c.id}`), proof: null })),
  placements: m.placements.map((p) => ({
    ...p,
    id: id("placement", `${m.id}:${p.id}`),
    // Placements at past openings that are not in the sample keep no opening.
    openingId: openingIds.has(p.openingId) ? id("opening", p.openingId) : null,
  })),
}));

const employers = state.employers.map((e) => ({ ...e, id: id("employer", e.id) }));

const openings = state.openings.map((o) => ({
  ...o,
  id: id("opening", o.id),
  employerId: id("employer", o.employerId),
  pay: o.pay ? { amount: cents(o.pay.amount), period: o.pay.period } : null,
  queue: [],
  // Who applied and who was accepted into a group name members by their demo id too.
  ...(o.applicants ? { applicants: o.applicants.map((x) => ({ ...x, memberId: id("member", x.memberId) })) } : {}),
  ...(o.decisions ? { decisions: o.decisions.map((x) => ({ ...x, memberId: id("member", x.memberId) })) } : {}),
}));

const buyouts = state.buyouts.map((b) => ({
  ...b,
  id: id("buyout", b.id),
  memberId: id("member", b.memberId),
  employerId: id("employer", b.employerId),
  openingId: b.openingId ? id("opening", b.openingId) : null,
  amount: cents(b.amount),
}));

process.stdout.write(JSON.stringify({ members, employers, openings, buyouts }, null, 2) + "\n");
