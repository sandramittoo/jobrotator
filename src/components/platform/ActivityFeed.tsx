"use client";

import { CircleCheck, CircleSlash, Clock, Megaphone, Send, SkipForward, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/format";
import { timeAgo } from "@/lib/platform/format";
import { nameShown } from "@/lib/platform/rotation";
import type { Opening, PlatformState } from "@/lib/platform/types";

export type ActivityEvent = { at: string; icon: LucideIcon; tone: string; text: string; detail: string };
type Event = ActivityEvent;

/**
 * What the rotation has been doing: posts, offers, yeses, noes and passes, newest
 * first. Employers see a first name once the work is offered to someone (and
 * for everyone in a rotation line), "Candidate 2" before that; the admin sees
 * full names.
 */
export function ActivityFeed({
  state,
  openings,
  view,
  limit = 8,
}: {
  state: PlatformState;
  openings: Opening[];
  view: "employer" | "admin";
  limit?: number;
}) {
  const names = new Map(state.members.map((m) => [m.id, m.name]));
  const employers = new Map(state.employers.map((e) => [e.id, e.name]));
  const now = new Date().toISOString();
  const events: Event[] = [];

  for (const o of openings) {
    events.push({
      at: o.posted,
      icon: Megaphone,
      tone: "bg-surface text-ink",
      text: view === "admin" ? `${employers.get(o.employerId) ?? "An employer"} posted ${o.title}` : `You posted ${o.title}`,
      detail: `${o.queue.length} matched in line`,
    });
    o.queue.forEach((e, i) => {
      const name = names.get(e.memberId) ?? "A member";
      const who =
        view === "admin" || e.state === "accepted" ? name : nameShown(o, e) ? name.split(" ")[0] : `Candidate ${i + 1}`;
      if (e.offeredAt && e.offeredAt <= now)
        events.push({ at: e.offeredAt, icon: Send, tone: "bg-accent-soft text-accent-deep", text: `Offer sent to ${who}`, detail: o.title });
      if (e.respondedAt && e.respondedAt <= now) {
        if (e.state === "accepted")
          events.push({ at: e.respondedAt, icon: CircleCheck, tone: "bg-[#e6f4ec] text-success", text: `${who} said yes`, detail: o.title });
        if (e.state === "declined")
          events.push({ at: e.respondedAt, icon: CircleSlash, tone: "bg-surface text-ink-soft", text: `${who} said no, so it moved on`, detail: o.title });
        if (e.state === "skipped") {
          const by = view === "admin" ? `${employers.get(o.employerId) ?? "The employer"} passed on` : "You passed on";
          events.push({ at: e.respondedAt, icon: SkipForward, tone: "bg-surface text-ink-soft", text: `${by} ${who}`, detail: o.title });
        }
        if (e.state === "expired")
          events.push({ at: e.respondedAt, icon: Clock, tone: "bg-surface text-ink-soft", text: `No answer from ${who}, so it moved on`, detail: o.title });
      }
    });
  }

  return <ActivityList events={events} limit={limit} />;
}

/** The feed markup: newest first, `limit` at most. */
export function ActivityList({ events, limit = 8 }: { events: ActivityEvent[]; limit?: number }) {
  const recent = [...events].sort((a, b) => b.at.localeCompare(a.at)).slice(0, limit);

  if (recent.length === 0) return <p className="text-ink-soft">Nothing yet. Activity shows here as the rotation runs.</p>;

  return (
    <ol className="relative flex flex-col gap-4">
      <span aria-hidden className="absolute top-2 bottom-2 left-[17px] w-px bg-line" />
      {recent.map((e, i) => (
        <li key={`${e.at}-${i}`} className="relative flex items-start gap-3">
          <span className={cn("relative grid size-9 shrink-0 place-items-center rounded-full ring-4 ring-paper", e.tone)}>
            <e.icon aria-hidden className="size-4" />
          </span>
          <div className="min-w-0 pt-0.5">
            <p className="text-sm leading-snug font-medium text-fg">{e.text}</p>
            <p className="mt-0.5 truncate text-sm text-mute">
              {e.detail ? `${e.detail} · ${timeAgo(e.at)}` : timeAgo(e.at)}
            </p>
          </div>
        </li>
      ))}
    </ol>
  );
}
