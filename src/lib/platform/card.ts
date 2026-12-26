import type { MemberCardView } from "./remoteTypes";
import type { Member, Placement } from "./types";

/**
 * The member card: a QR code a member shows an employer or Job Rotator staff,
 * opening a page that confirms who they are to us. Shared by both stores so
 * the demo card shows exactly what the API's would.
 */

/** "Ada Lovelace" as "Ada L.": enough to match a face, not enough to look someone up. Port of TrustEndpoints.ShortName. */
export function shortName(name: string) {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length < 2) return parts[0] ?? "";
  return `${parts[0]} ${parts[parts.length - 1][0].toUpperCase()}.`;
}

/** The address the QR code holds. */
export function cardUrl(token: string, origin = typeof window === "undefined" ? "" : window.location.origin) {
  return `${origin}/card/${token}`;
}

/** Card codes are 22 URL-safe characters; anything else is not worth looking up. */
export const isCardToken = (token: string) => /^[A-Za-z0-9_-]{22}$/.test(token);

/** Takes out an email address or phone number someone typed into their own words. Port of TrustEndpoints.HideContacts. */
export function hideContacts(text: string) {
  return text
    .replace(/[^\s@<>()]+@[^\s@<>()]+\.[A-Za-z]{2,}/g, "[hidden]")
    .replace(/\+?\(?\d[\d\s().-]{8,}\d/g, (m) => (m.replace(/\D/g, "").length >= 10 ? "[hidden]" : m));
}

const DAY = 86_400_000;

/** Days on placements so far, each day counted once. */
function daysWorked(worked: Placement[], today: string) {
  let days = 0;
  let counted = -Infinity;
  for (const p of [...worked].sort((a, b) => a.start.localeCompare(b.start))) {
    const from = Math.max(Date.parse(p.start) / DAY, counted + 1);
    const to = Date.parse(p.end && p.end < today ? p.end : today) / DAY;
    if (to < from) continue;
    days += to - from + 1;
    counted = to;
  }
  return days;
}

/** Demo: the card the API would send for this member. Port of TrustEndpoints.Card. */
export function cardFromMember(m: Member, today = new Date().toLocaleDateString("en-CA")): MemberCardView {
  // Work booked for later is not a record yet.
  const worked = m.placements.filter((p) => p.start <= today);
  const roles = new Map<string, MemberCardView["work"][number]>();
  for (const p of worked) {
    const key = JSON.stringify([p.title, p.employer]);
    const end = !p.end || p.end >= today ? null : p.end;
    const role = roles.get(key);
    if (!role) roles.set(key, { title: p.title, employer: p.employer, start: p.start, end, stints: 1, reference: p.reference, hired: !!p.hired });
    else {
      role.start = p.start < role.start ? p.start : role.start;
      role.end = role.end && end ? (end > role.end ? end : role.end) : null;
      role.stints += 1;
      role.reference ||= p.reference;
      role.hired ||= !!p.hired;
    }
  }
  return {
    name: shortName(m.name),
    memberSince: m.joined,
    status: m.status,
    agreementSignedAt: m.agreement?.signedAt ?? null,
    agreementVersion: m.agreement?.version ?? null,
    phoneVerified: !!m.phoneVerifiedAt,
    headline: hideContacts(m.headline),
    about: hideContacts(m.about),
    location: m.location,
    anyLocation: m.anyLocation,
    skills: m.skills.map(({ field, title, years }) => ({ field, title, years })),
    kinds: m.kinds,
    hours: m.hours,
    availableFrom: m.availableFrom > today ? m.availableFrom : null,
    resumeOnFile: !!m.resume,
    resumeOnCard: !!m.resume?.onCard,
    credentials: [...m.credentials]
      .sort((a, b) => Number(b.verified) - Number(a.verified) || a.name.localeCompare(b.name))
      .map(({ kind, name, issuer, year, expires, verified }) => ({ kind, name, issuer, year, expires, verified })),
    work: [...roles.values()].sort((a, b) => (b.end ?? "9999").localeCompare(a.end ?? "9999") || b.start.localeCompare(a.start)),
    placements: worked.length,
    references: worked.filter((p) => p.reference).length,
    daysWorked: daysWorked(worked, today),
  };
}
