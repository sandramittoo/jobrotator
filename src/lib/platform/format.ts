import { PAY_PERIOD_LABELS } from "@/data/jobs";
import type { Opening } from "./types";

const formats = (timeZone: string) => ({
  day: new Intl.DateTimeFormat("en-CA", { month: "short", day: "numeric", timeZone }),
  year: new Intl.DateTimeFormat("en-CA", { month: "short", day: "numeric", year: "numeric", timeZone }),
});
const calendar = formats("UTC");
// A moment falls on the day it was in Toronto, where the business is. In UTC an evening is already tomorrow.
const moment = formats("America/Toronto");

/** "Dec 19" for a YYYY-MM-DD date, or for the Toronto day a full timestamp falls on. */
export function shortDate(iso: string, withYear = false) {
  const dateOnly = iso.length === 10;
  const f = dateOnly ? calendar : moment;
  return (withYear ? f.year : f.day).format(new Date(dateOnly ? `${iso}T00:00:00Z` : iso));
}

export function dateRange(start: string, end: string | null) {
  if (!end) return `From ${shortDate(start)}`;
  if (start === end) return shortDate(start);
  // "Dec 25 to Dec 31" would read as a week when it is a year and a week.
  const years = start.slice(0, 4) !== end.slice(0, 4);
  return `${shortDate(start, years)} to ${shortDate(end, years)}`;
}

/** Whole weeks or days between two dates, for "2 weeks of cover". */
export function duration(start: string, end: string | null) {
  if (!end) return "Ongoing";
  const days = Math.round((Date.parse(end) - Date.parse(start)) / 86_400_000) + 1;
  if (days <= 1) return "1 day";
  if (days < 14) return `${days} days`;
  if (days < 70) return `${Math.round(days / 7)} weeks`;
  return `${Math.round(days / 30)} months`;
}

export function formatPay(pay: Opening["pay"]) {
  if (!pay) return "Volunteer";
  const amount =
    pay.period === "year" ? `$${Math.round(pay.amount / 1000)}k` : `$${pay.amount.toLocaleString("en-CA")}`;
  return amount + PAY_PERIOD_LABELS[pay.period].short;
}

/** Whether a moment is still to come. */
export function isFuture(iso: string | null | undefined, now = Date.now()) {
  return !!iso && Date.parse(iso) > now;
}

/** "in 47 hours", "in 2 days", "now". */
export function timeLeft(iso: string, now = Date.now()) {
  const ms = Date.parse(iso) - now;
  if (ms <= 0) return "now";
  const hours = Math.floor(ms / 3_600_000);
  if (hours < 1) return `in ${Math.max(1, Math.round(ms / 60_000))} minutes`;
  if (hours < 48) return `in ${hours} ${hours === 1 ? "hour" : "hours"}`;
  return `in ${Math.round(hours / 24)} days`;
}

export function timeAgo(iso: string, now = Date.now()) {
  const ms = now - Date.parse(iso);
  const mins = Math.round(ms / 60_000);
  if (mins < 1) return "just now";
  if (mins < 60) return `${mins} min ago`;
  const hours = Math.round(mins / 60);
  if (hours < 24) return `${hours} ${hours === 1 ? "hour" : "hours"} ago`;
  const days = Math.round(hours / 24);
  return `${days} ${days === 1 ? "day" : "days"} ago`;
}

export function ordinal(n: number) {
  const s = ["th", "st", "nd", "rd"];
  const v = n % 100;
  return n + (s[(v - 20) % 10] || s[v] || s[0]);
}

export const TIER_LABELS = ["Primary skill", "Second skill", "Third skill"] as const;

/** How long someone has done a kind of work. Everyone starts somewhere, so none yet reads as a fact and not a zero. */
export const yearsText = (years: number) => (years === 0 ? "just starting" : `${years} ${years === 1 ? "year" : "years"}`);
