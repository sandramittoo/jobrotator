"use client";

/**
 * The demo platform store. It keeps everything in this browser's
 * localStorage so the whole product can be tried with no backend.
 *
 * Screens only use `platform` (the PlatformApi below) and `usePlatform()`.
 * When the backend lands, each action becomes an API call with the same
 * name and arguments, and the rotation rules in rotation.ts move to the
 * server unchanged.
 */
import { useSyncExternalStore } from "react";
import { toE164 } from "./phone";
import type { Category } from "@/data/jobs";
import { nichesFor } from "./niches";
import {
  addDays,
  advance,
  applied,
  approved,
  buildQueue,
  businessDay,
  canApply,
  decide,
  endStints,
  leave,
  overlaps,
  respond,
  skipNext,
  turnedDown,
  workDates,
  workingOn,
} from "./rotation";
import { DEMO_PASSWORD, SAMPLE_HASH, seedState, STATE_VERSION } from "./seed";
import type {
  Account,
  Employer,
  Member,
  MemberStatus,
  Opening,
  OpeningStatus,
  Pass,
  PlatformState,
  Role,
  Session,
} from "./types";
import { finishedJoining } from "./phoneCheck";

const KEY = "jobrotator:platform";
const listeners = new Set<() => void>();
let cache: { raw: string | null; state: PlatformState } | null = null;

export const DUPLICATE_PHONE =
  "That phone number is already on another Job Rotator account. Each person can have one account: sign in to that one, or contact us if this is a mistake.";

/** 128 random bits, URL-safe: 22 characters, the same shape as the API's card codes. */
function newToken() {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return btoa(String.fromCharCode(...bytes))
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/, "");
}

function newId(prefix: string) {
  return `${prefix}-${Math.random().toString(36).slice(2, 9)}`;
}

function read(): PlatformState {
  let raw: string | null = null;
  try {
    raw = window.localStorage.getItem(KEY);
  } catch {
    // Storage blocked: fall back to an in-memory demo for this visit.
  }
  if (cache && cache.raw === raw) return cache.state;
  let state: PlatformState | null = null;
  if (raw) {
    try {
      const parsed = JSON.parse(raw) as PlatformState;
      if (parsed?.version === STATE_VERSION && Array.isArray(parsed.members)) state = parsed;
    } catch {
      state = null;
    }
  }
  if (!state) {
    state = seedState();
    raw = write(state);
  }
  cache = { raw, state };
  return state;
}

function write(state: PlatformState) {
  const raw = JSON.stringify(state);
  try {
    window.localStorage.setItem(KEY, raw);
  } catch {
    // Ignore: the in-memory cache still holds the state for this visit.
  }
  return raw;
}

function commit(next: PlatformState) {
  cache = { raw: write(next), state: next };
  listeners.forEach((l) => l());
}

function subscribe(onChange: () => void) {
  listeners.add(onChange);
  const onStorage = (e: StorageEvent) => e.key === KEY && onChange();
  window.addEventListener("storage", onStorage);
  return () => {
    listeners.delete(onChange);
    window.removeEventListener("storage", onStorage);
  };
}

/** Re-runs the rotation for every open opening against the current members. */
function rerun(state: PlatformState, now = new Date()): PlatformState {
  return {
    ...state,
    openings: state.openings.map((o) => {
      if (o.status !== "open") return o;
      // A finished stint starts a new round of a rotation role before the line is rebuilt.
      const round = endStints(o, now);
      return advance(
        { ...round, queue: buildQueue(round, state.members, now) },
        now,
      );
    }),
  };
}

function update(fn: (s: PlatformState) => PlatformState) {
  commit(fn(read()));
}

/* ---------- accounts ---------- */

async function hashPassword(email: string, password: string) {
  const data = new TextEncoder().encode(`jobrotator:${email.trim().toLowerCase()}:${password}`);
  const digest = await crypto.subtle.digest("SHA-256", data);
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function accountEmail(s: PlatformState, a: Account) {
  if (a.role === "member") return s.members.find((m) => m.id === a.memberId)?.email ?? "";
  if (a.role === "employer") return s.employers.find((e) => e.id === a.employerId)?.email ?? "";
  return a.email;
}

function findAccount(s: PlatformState, email: string) {
  const want = email.trim().toLowerCase();
  return (
    s.accounts.find((a) => accountEmail(s, a).toLowerCase() === want) ?? null
  );
}

function sessionFor(a: Account): Session {
  if (a.role === "member") return { role: "member", memberId: a.memberId };
  if (a.role === "employer") return { role: "employer", employerId: a.employerId };
  return { role: "admin" };
}

/* ---------- inputs ---------- */

export type NewMember = Omit<
  Member,
  | "id"
  | "status"
  | "joined"
  | "lastPlaced"
  | "placements"
  | "agreement"
  | "phoneVerifiedAt"
>;
export type MemberPatch = Partial<Omit<Member, "id" | "joined" | "placements">>;
export type NewEmployer = Omit<Employer, "id" | "joined">;
export type NewOpening = Omit<
  Opening,
  "id" | "status" | "posted" | "queue" | "origin" | "applicants" | "decisions"
>;

/* ---------- the API every screen uses ---------- */

export const platform = {
  /** Checks an email and password and starts a session. */
  async signInWithPassword(
    email: string,
    password: string,
  ): Promise<{ ok: true; role: Role } | { ok: false; error: string }> {
    const s = read();
    const account = findAccount(s, email);
    const hash = account ? await hashPassword(email, password) : "";
    const ok =
      account !== null &&
      (account.passwordHash === SAMPLE_HASH ? password === DEMO_PASSWORD : account.passwordHash === hash);
    if (!ok) return { ok: false, error: "That email and password do not match. Check them and try again." };
    update((x) => ({ ...x, session: sessionFor(account) }));
    return { ok: true, role: account.role };
  },

  emailTaken(email: string) {
    return findAccount(read(), email) !== null;
  },

  signIn(session: Session) {
    update((s) => ({ ...s, session }));
  },

  signOut() {
    update((s) => ({ ...s, session: null }));
  },

  /**
   * Expires unanswered offers, marks members placed on the day work they said
   * yes to starts, and frees them once no placement covers today.
   */
  tick() {
    const s = read();
    const t = businessDay(new Date());
    let changed = false;
    const members = s.members.map((m) => {
      const working = workingOn(m, t);
      if (m.status === "available" && working) {
        changed = true;
        return { ...m, status: "placed" as const };
      }
      if (m.status === "placed" && !working) {
        changed = true;
        return { ...m, status: "available" as const };
      }
      return m;
    });
    const next = rerun({ ...s, members });
    if (changed || JSON.stringify(next.openings) !== JSON.stringify(s.openings)) commit(next);
  },

  async joinAsMember(input: NewMember, password: string): Promise<Member> {
    const passwordHash = await hashPassword(input.email, password);
    const member: Member = {
      ...input,
      id: newId("m"),
      status: "available",
      joined: new Date().toISOString(),
      lastPlaced: null,
      placements: [],
      agreement: null,
      phoneVerifiedAt: null,
    };
    update((s) =>
      rerun({
        ...s,
        members: [...s.members, member],
        accounts: [...s.accounts, { role: "member", memberId: member.id, passwordHash }],
        session: { role: "member", memberId: member.id },
      }),
    );
    return member;
  },

  updateMember(id: string, patch: MemberPatch) {
    update((s) =>
      rerun({
        ...s,
        members: s.members.map((m) => {
          if (m.id !== id) return m;
          // A different number has to be confirmed again, as the API requires.
          const newNumber =
            patch.phone !== undefined &&
            toE164(patch.phone) !== toE164(m.phone);
          return {
            ...m,
            ...patch,
            ...(newNumber ? { phoneVerifiedAt: null } : {}),
          };
        }),
      }),
    );
  },

  /**
   * Demo stand-in for Clerk's text code: any six digits confirm the number.
   * The one-account-per-number rule is real: a number another member has
   * confirmed is refused, as the API refuses it.
   */
  confirmPhone(
    id: string,
    phone: string,
  ): { ok: true } | { ok: false; message: string } {
    const e164 = toE164(phone);
    if (!e164)
      return {
        ok: false,
        message:
          "Enter a phone number with its area code, for example 416-555-0100.",
      };
    const s = read();
    if (
      s.members.some(
        (m) => m.id !== id && m.phoneVerifiedAt && toE164(m.phone) === e164,
      )
    )
      return { ok: false, message: DUPLICATE_PHONE };
    update((st) =>
      rerun({
        ...st,
        members: st.members.map((m) =>
          m.id === id
            ? {
                ...m,
                phone: phone.trim(),
                phoneVerifiedAt: new Date().toISOString(),
              }
            : m,
        ),
      }),
    );
    return { ok: true };
  },

  /** The member signs the agreement by typing their full name. */
  signAgreement(id: string, version: number, signedName: string) {
    update((s) =>
      rerun({
        ...s,
        members: s.members.map((m) =>
          m.id === id
            ? {
                ...m,
                agreement: {
                  version,
                  signedName: signedName.trim().replace(/\s+/g, " "),
                  signedAt: new Date().toISOString(),
                },
              }
            : m,
        ),
      }),
    );
  },

  /** The member's QR card code, made the first time it is asked for. */
  cardToken(id: string) {
    const s = read();
    const existing = s.cards?.[id];
    if (existing) return existing;
    const token = newToken();
    commit({ ...s, cards: { ...s.cards, [id]: token } });
    return token;
  },

  /** A new card code; the old QR code stops working. */
  resetCard(id: string) {
    const token = newToken();
    update((s) => ({ ...s, cards: { ...s.cards, [id]: token } }));
    return token;
  },

  /** The member a card code belongs to, or null. */
  memberForCard(token: string) {
    const s = read();
    const id = Object.entries(s.cards ?? {}).find(([, t]) => t === token)?.[0];
    return id ? (s.members.find((m) => m.id === id) ?? null) : null;
  },

  /** Admin: mark a member's degree or certificate as checked (or not). */
  verifyCredential(memberId: string, credentialId: string, verified: boolean) {
    update((s) => ({
      ...s,
      members: s.members.map((m) =>
        m.id === memberId
          ? {
              ...m,
              credentials: m.credentials.map((c) =>
                c.id === credentialId ? { ...c, verified } : c,
              ),
            }
          : m,
      ),
    }));
  },

  /**
   * A placed member who says they are available again is saying their
   * placement is over, so it ends: yesterday when it started before today, or
   * today when it only started today (they stay placed until tomorrow). As
   * RotationEngine.SetMemberStatusAsync.
   */
  setMemberStatus(id: string, status: MemberStatus) {
    const member = read().members.find((m) => m.id === id);
    if (member?.status === "placed" && status === "available") {
      const t = businessDay(new Date());
      const lastDay = (p: { start: string }) => (p.start < t ? addDays(t, -1) : t);
      const over = member.placements.filter((p) => overlaps(p.start, p.end, t, t));
      const placements = member.placements.map((p) => (over.includes(p) ? { ...p, end: lastDay(p) } : p));
      update((s) =>
        rerun({
          ...s,
          // The role's own line has to know too, or the days they are not coming stay booked.
          openings: s.openings.map((o) => {
            const work = over.findLast((p) => p.openingId === o.id);
            return work ? leave(o, id, lastDay(work)) : o;
          }),
          members: s.members.map((m) =>
            m.id === id
              ? { ...m, placements, status: workingOn({ ...m, placements }, t) ? ("placed" as const) : "available" }
              : m,
          ),
        }),
      );
      return;
    }
    platform.updateMember(id, { status });
  },

  /**
   * A member leaves work they said yes to. Work under way finishes today and
   * they are free from tomorrow; work that has not started is given up, and so
   * is work starting today when they say they never came. Whoever is next in
   * line is offered what is left. "already" means it ends today as it is. As
   * RotationEngine.LeaveWorkAsync; the demo has nobody to send the reason to.
   */
  leaveWork(openingId: string, memberId: string, notStarted: boolean): { lastDay: string | null } | "none" | "already" {
    const s = read();
    const now = new Date();
    const t = businessDay(now);
    const member = s.members.find((m) => m.id === memberId);
    const work = member?.placements.findLast((p) => p.openingId === openingId && !p.hired && (p.end === null || p.end >= t));
    if (!member || !work || !s.openings.some((o) => o.id === openingId)) return "none";
    const givenUp = work.start > t || (work.start === t && notStarted);
    if (!givenUp && work.end === t) return "already";
    const lastDay = givenUp ? null : t;
    const placements = givenUp
      ? member.placements.filter((p) => p !== work)
      : member.placements.map((p) => (p === work ? { ...p, end: t } : p));
    // Work given up on its first day had already marked them as placed.
    const status = member.status === "placed" && !workingOn({ ...member, placements }, t) ? ("available" as const) : member.status;
    update((st) =>
      rerun(
        {
          ...st,
          members: st.members.map((m) => (m.id === memberId ? { ...m, placements, status } : m)),
          openings: st.openings.map((o) => (o.id === openingId ? leave(o, memberId, lastDay) : o)),
        },
        now,
      ),
    );
    return { lastDay };
  },

  /**
   * A member says yes or no to an offer. Saying yes books the work and takes
   * back their other offers whose dates overlap it; they count as placed only
   * from the day it starts.
   */
  respondToOffer(openingId: string, memberId: string, accept: boolean) {
    // As the API: a yes waits until they have finished joining. Passing is always allowed.
    const who = read().members.find((m) => m.id === memberId);
    if (accept && (!who || !finishedJoining(who))) return;
    update((s) => {
      const now = new Date();
      let openings = s.openings.map((o) =>
        o.id === openingId ? respond(o, memberId, accept, now) : o,
      );
      let members = s.members;
      if (accept) {
        const o = openings.find((x) => x.id === openingId)!;
        const employer = s.employers.find((e) => e.id === o.employerId);
        // A rotation stint has its own dates; a one-off placement runs for the opening's.
        const entry = o.queue.find((e) => e.memberId === memberId);
        const start = entry?.stintStart ?? o.start;
        const end = entry?.stintStart ? (entry.stintEnd ?? null) : o.end;
        openings = openings.map((x) => {
          if (x.id === openingId || !x.queue.some((e) => e.memberId === memberId && e.state === "offered")) return x;
          const dates = workDates(x, now);
          return overlaps(start, end, dates.from, dates.to) ? respond(x, memberId, false, now) : x;
        });
        members = members.map((m) =>
          m.id === memberId
            ? {
                ...m,
                // Work that starts later leaves them free until then; tick marks them placed on the day.
                status: start <= businessDay(now) ? ("placed" as const) : m.status,
                lastPlaced: now.toISOString(),
                placements: [
                  ...m.placements,
                  {
                    id: newId("p"),
                    openingId,
                    title: o.title,
                    employer: employer?.name ?? "Employer",
                    start,
                    end,
                    reference: false,
                  },
                ],
              }
            : m,
        );
      }
      return rerun({ ...s, openings, members }, now);
    });
  },

  async registerEmployer(input: NewEmployer, password: string): Promise<Employer> {
    const passwordHash = await hashPassword(input.email, password);
    const employer: Employer = { ...input, id: newId("e"), joined: new Date().toISOString() };
    update((s) => ({
      ...s,
      employers: [...s.employers, employer],
      accounts: [...s.accounts, { role: "employer", employerId: employer.id, passwordHash }],
      session: { role: "employer", employerId: employer.id },
    }));
    return employer;
  },

  /** Posts an opening; it goes live at once and the first offers go out. */
  postOpening(input: NewOpening): Opening {
    const draft: Opening = {
      ...input,
      id: newId("o"),
      status: "open",
      posted: new Date().toISOString(),
      origin: "posted",
      queue: [],
    };
    let created = draft;
    update((s) => {
      const now = new Date();
      created = advance({ ...draft, queue: buildQueue(draft, s.members, now) }, now);
      return { ...s, openings: [created, ...s.openings] };
    });
    return created;
  },

  setOpeningStatus(id: string, status: OpeningStatus) {
    update((s) =>
      rerun({
        ...s,
        openings: s.openings.map((o) => {
          if (o.id !== id) return o;
          // Pausing or closing withdraws open offers so nobody is left hanging.
          const queue =
            status === "open"
              ? o.queue
              : o.queue.map((e) =>
                  e.state === "offered"
                    ? {
                        ...e,
                        state: "waiting" as const,
                        offeredAt: null,
                        respondBy: null,
                      }
                    : e,
                );
          return { ...o, status, queue };
        }),
      }),
    );
  },

  /**
   * A member applies to one role, which puts them in its line even outside
   * their niche, as long as they meet its hard requirements. Returns false when
   * they cannot (already in it, or a requirement is missing).
   */
  applyToRole(openingId: string, memberId: string) {
    const s = read();
    const opening = s.openings.find((o) => o.id === openingId);
    const member = s.members.find((m) => m.id === memberId);
    if (!opening || !member) return false;
    if (applied(member, opening)) return true;
    if (!canApply(member, opening)) return false;
    const application = { memberId, appliedAt: new Date().toISOString() };
    update((st) =>
      rerun({
        ...st,
        openings: st.openings.map((o) =>
          o.id === openingId
            ? { ...o, applicants: [...(o.applicants ?? []), application] }
            : o,
        ),
      }),
    );
    return true;
  },

  /** Takes an application back; someone who only matched by applying leaves the line unless they hold an offer or a stint. */
  withdrawApplication(openingId: string, memberId: string) {
    update((s) =>
      rerun({
        ...s,
        openings: s.openings.map((o) =>
          o.id === openingId
            ? {
                ...o,
                applicants: (o.applicants ?? []).filter(
                  (a) => a.memberId !== memberId,
                ),
              }
            : o,
        ),
      }),
    );
  },

  /**
   * Employer (or admin, with employerId null): accept someone into a rotation
   * role's group, or turn them down with a reason only admins read. "booked"
   * means they have a stint booked, so they cannot be turned down yet.
   */
  decideCandidate(
    openingId: string,
    employerId: string | null,
    memberId: string,
    accept: boolean,
    reason = "",
  ): "saved" | "none" | "booked" {
    const s = read();
    const opening = s.openings.find(
      (o) => o.id === openingId && (employerId === null || o.employerId === employerId),
    );
    const entry = opening?.queue.find((e) => e.memberId === memberId);
    if (!opening?.rotation || !entry || (opening.status !== "open" && opening.status !== "paused")) return "none";
    if (accept ? approved(opening, memberId) && entry.state !== "skipped" : turnedDown(opening, memberId)) return "saved";
    const now = new Date();
    if (!accept && entry.state === "accepted" && (entry.stintEnd ?? "") >= businessDay(now)) return "booked";
    const pass: Pass = {
      id: newId("pass"),
      openingId,
      employerId: opening.employerId,
      memberId,
      reason: reason.trim(),
      at: now.toISOString(),
    };
    update((st) =>
      rerun(
        {
          ...st,
          openings: st.openings.map((o) => (o.id === openingId ? decide(o, memberId, accept, now) : o)),
          passes: accept ? st.passes : [...(st.passes ?? []), pass],
        },
        now,
      ),
    );
    return "saved";
  },

  /** Employer: pass on the next person in line, with a reason only admins read. Returns false when nobody is next. */
  passOnNext(openingId: string, employerId: string, reason: string) {
    const s = read();
    const opening = s.openings.find(
      (o) => o.id === openingId && o.employerId === employerId,
    );
    if (!opening) return false;
    const now = new Date();
    const { opening: after, skipped } = skipNext(opening, now);
    if (!skipped) return false;
    const pass: Pass = {
      id: newId("pass"),
      openingId,
      employerId,
      memberId: skipped,
      reason: reason.trim(),
      at: now.toISOString(),
    };
    update((st) =>
      rerun(
        {
          ...st,
          openings: st.openings.map((o) => (o.id === openingId ? after : o)),
          passes: [...(st.passes ?? []), pass],
        },
        now,
      ),
    );
    return true;
  },

  /** Employer: the stint under way finishes today, the member is free from tomorrow, and the next person is offered what is left. */
  endStint(
    openingId: string,
    employerId: string,
  ): "ended" | "none" | "already" {
    const s = read();
    const opening = s.openings.find(
      (o) => o.id === openingId && o.employerId === employerId,
    );
    const t = businessDay(new Date());
    const stint = opening?.queue.find(
      (e) =>
        e.state === "accepted" &&
        e.stintStart &&
        e.stintEnd &&
        e.stintStart <= t &&
        e.stintEnd >= t,
    );
    if (!opening || !stint) return "none";
    const left = platform.leaveWork(openingId, stint.memberId, false);
    if (typeof left === "string") return left;
    return "ended";
  },

  /** Admin: add a niche to a field. Returns false when the field already has it. */
  addNiche(field: Category, name: string) {
    const s = read();
    const clean = name.trim();
    if (
      nichesFor(field, s.niches).some(
        (n) => n.toLowerCase() === clean.toLowerCase(),
      )
    )
      return false;
    update((st) => ({
      ...st,
      niches: { ...st.niches, [field]: [...(st.niches?.[field] ?? []), clean] },
    }));
    return true;
  },

  /** Employer: offer to buy out a member's contract and hire them permanently. */
  offerBuyout(input: {
    memberId: string;
    employerId: string;
    openingId: string | null;
    role: string;
    amount: number;
    message: string;
  }) {
    update((s) => ({
      ...s,
      buyouts: [
        {
          ...input,
          id: newId("b"),
          status: "offered" as const,
          createdAt: new Date().toISOString(),
          respondedAt: null,
          paidAt: null,
        },
        ...s.buyouts,
      ],
    }));
  },

  /**
   * Member: accept or decline a buyout. Accepting means they are hired
   * permanently: they leave every line and any open offers pass on.
   */
  respondToBuyout(id: string, accept: boolean) {
    update((s) => {
      const now = new Date();
      const buyout = s.buyouts.find((b) => b.id === id);
      if (!buyout || buyout.status !== "offered") return s;
      const buyouts = s.buyouts.map((b) =>
        b.id === id ? { ...b, status: accept ? ("accepted" as const) : ("declined" as const), respondedAt: now.toISOString() } : b,
      );
      if (!accept) return { ...s, buyouts };
      const employer = s.employers.find((e) => e.id === buyout.employerId);
      const members = s.members.map((m) => {
        if (m.id !== buyout.memberId) return m;
        const placements = [...m.placements];
        const last = placements.at(-1);
        if (last && last.employer === employer?.name) placements[placements.length - 1] = { ...last, hired: true };
        else
          placements.push({
            id: newId("p"),
            openingId: buyout.openingId ?? "permanent",
            title: buyout.role,
            employer: employer?.name ?? "Employer",
            start: now.toISOString().slice(0, 10),
            end: null,
            reference: false,
            hired: true,
          });
        return { ...m, status: "hired" as const, placements };
      });
      // Their outstanding offers go to the next person in line.
      const openings = s.openings.map((o) =>
        o.queue.some((e) => e.memberId === buyout.memberId && e.state === "offered")
          ? respond(o, buyout.memberId, false, now)
          : o,
      );
      return rerun({ ...s, buyouts, members, openings }, now);
    });
  },

  /** Admin: the buyout has been paid out to the member as startup money. */
  markBuyoutPaid(id: string) {
    update((s) => ({
      ...s,
      buyouts: s.buyouts.map((b) =>
        b.id === id && b.status === "accepted" ? { ...b, status: "paid" as const, paidAt: new Date().toISOString() } : b,
      ),
    }));
  },

  resetDemo() {
    commit(seedState());
  },
};

export type PlatformApi = typeof platform;

/** The platform state, or null during the server render and first paint. */
export function usePlatform(): PlatformState | null {
  return useSyncExternalStore(subscribe, read, () => null);
}

/* ---------- small selectors ---------- */

export function currentMember(s: PlatformState) {
  const session = s.session;
  return session?.role === "member" ? (s.members.find((m) => m.id === session.memberId) ?? null) : null;
}

export function currentEmployer(s: PlatformState) {
  const session = s.session;
  return session?.role === "employer" ? (s.employers.find((e) => e.id === session.employerId) ?? null) : null;
}

export function employerName(s: PlatformState, id: string) {
  return s.employers.find((e) => e.id === id)?.name ?? "Employer";
}
