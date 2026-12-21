import type { MemberCardView } from "./remoteTypes";
import type { Member } from "./types";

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

/** Demo: the card the API would send for this member. */
export function cardFromMember(m: Member): MemberCardView {
  return {
    name: shortName(m.name),
    memberSince: m.joined,
    status: m.status,
    agreementSignedAt: m.agreement?.signedAt ?? null,
    agreementVersion: m.agreement?.version ?? null,
    phoneVerified: !!m.phoneVerifiedAt,
    credentials: m.credentials
      .filter((c) => c.verified)
      .sort((a, b) => a.name.localeCompare(b.name))
      .map((c) => ({ name: c.name, issuer: c.issuer, expires: c.expires })),
    placements: m.placements.length,
    references: m.placements.filter((p) => p.reference).length,
  };
}
