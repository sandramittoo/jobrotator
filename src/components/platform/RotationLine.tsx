"use client";

import { BadgeCheck, Info, Mail, MapPin, Phone } from "lucide-react";
import { useState } from "react";
import { cn } from "@/lib/format";
import { TIER_LABELS, timeLeft } from "@/lib/platform/format";
import type { Member, Opening } from "@/lib/platform/types";
import { BuyoutControl } from "./BuyoutControl";
import { QueueStateChip } from "./ui";

const SHOWN = 6;

/**
 * The line of people for one opening, in rotation order.
 *
 * Employers see who is in line only by their match ("Candidate 2, primary
 * skill, same city"). A name and contact details appear once that person
 * says yes, so nobody is picked or skipped for who they are.
 */
export function RotationLine({
  opening,
  members,
  view,
}: {
  opening: Opening;
  members: Map<string, Member>;
  view: "employer" | "admin";
}) {
  const [all, setAll] = useState(false);
  // Once an opening is filled or closed, people still waiting were never needed.
  const queue =
    opening.status === "filled" || opening.status === "closed"
      ? opening.queue.filter((e) => e.state !== "waiting")
      : opening.queue;
  const rows = all ? queue : queue.slice(0, SHOWN);

  if (queue.length === 0) {
    return (
      <p className="rounded-xl bg-surface px-4 py-5 text-ink-soft">
        Nobody matches this opening yet. New members who fit join the line automatically.
      </p>
    );
  }

  return (
    <div>
      <ol className="flex flex-col gap-2">
        {rows.map((entry, i) => {
          const m = members.get(entry.memberId);
          const reveal = view === "admin" || entry.state === "accepted";
          const done = entry.state === "declined" || entry.state === "expired";
          return (
            <li
              key={entry.memberId}
              className={cn(
                "flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl border px-4 py-3 transition-colors",
                entry.state === "offered" && "border-accent bg-accent-soft/50",
                entry.state === "accepted" && "border-success/30 bg-[#e6f4ec]/60",
                entry.state === "waiting" && "border-line",
                done && "border-line bg-surface/60 text-mute",
              )}
            >
              <span
                className={cn(
                  "grid size-9 shrink-0 place-items-center rounded-full font-display text-sm font-bold tabular-nums",
                  done ? "bg-line text-mute" : "bg-ink text-paper",
                )}
              >
                {i + 1}
              </span>
              <div className="min-w-0 flex-1">
                <p className={cn("font-medium", done ? "text-mute line-through decoration-1" : "text-fg")}>
                  {reveal && m ? m.name : `Candidate ${i + 1}`}
                </p>
                <p className="mt-0.5 flex flex-wrap items-center gap-x-2 text-sm text-ink-soft">
                  <span>{TIER_LABELS[entry.tier]}</span>
                  <span aria-hidden>·</span>
                  <span className="inline-flex items-center gap-1">
                    <MapPin aria-hidden className="size-3.5" />
                    {entry.sameCity ? "Same city" : "Will travel"}
                  </span>
                  {opening.requiredCredentials.length > 0 && (
                    <>
                      <span aria-hidden>·</span>
                      <span className="inline-flex items-center gap-1">
                        <BadgeCheck aria-hidden className="size-3.5" />
                        Certificates checked
                      </span>
                    </>
                  )}
                  {entry.state === "offered" && entry.respondBy && (
                    <>
                      <span aria-hidden>·</span>
                      <span>Answer due {timeLeft(entry.respondBy)}</span>
                    </>
                  )}
                </p>
                {entry.state === "accepted" && m && (
                  <p className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-sm text-fg">
                    <a href={`mailto:${m.email}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                      <Mail aria-hidden className="size-3.5" />
                      {m.email}
                    </a>
                    {m.phone && (
                      <a href={`tel:${m.phone.replace(/\s/g, "")}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                        <Phone aria-hidden className="size-3.5" />
                        {m.phone}
                      </a>
                    )}
                  </p>
                )}
                {entry.state === "accepted" && m && view === "employer" && (
                  <div className="mt-3">
                    <BuyoutControl member={m} employerId={opening.employerId} openingId={opening.id} role={opening.title} />
                  </div>
                )}
              </div>
              <QueueStateChip state={entry.state} />
            </li>
          );
        })}
      </ol>
      {queue.length > SHOWN && (
        <button
          type="button"
          onClick={() => setAll((v) => !v)}
          className="mt-3 text-sm font-medium text-fg underline decoration-line-strong underline-offset-4 hover:decoration-ink"
        >
          {all ? "Show fewer" : `Show all ${queue.length} in line`}
        </button>
      )}
      <p className="mt-4 flex items-start gap-2 text-sm text-mute">
        <Info aria-hidden className="mt-0.5 size-3.5 shrink-0" />
        {view === "employer"
          ? "The order is set by skill match, then city, then who has waited longest. Names appear when someone says yes."
          : "Order: skill match, then city, then longest wait, then join date. Membership plan never changes a place."}
      </p>
    </div>
  );
}
