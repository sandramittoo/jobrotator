"use client";

import { BadgeCheck, CalendarRange, Check, Info, Mail, MapPin, Phone, RotateCcw, SkipForward, Square, UserRound } from "lucide-react";
import { useState, type FormEvent, type ReactNode } from "react";
import { Button } from "@/components/ui/Button";
import { Textarea } from "@/components/ui/fields";
import { FormMessage } from "@/components/ui/FormMessage";
import { cn } from "@/lib/format";
import { dateRange, TIER_LABELS, timeLeft } from "@/lib/platform/format";
import { businessDay, nameShown } from "@/lib/platform/rotation";
import { platform } from "@/lib/platform/store";
import type { Member, Opening, OpeningStatus, QueueState, RotationPlan } from "@/lib/platform/types";
import { useSave } from "@/lib/useSave";
import { BuyoutControl } from "./BuyoutControl";
import { EndWork } from "./EndWork";
import { Chip, QueueStateChip } from "./ui";

const SHOWN = 6;

/**
 * The line of people for one opening, in rotation order.
 *
 * On a one-off line an employer sees people by their match ("Candidate 2,
 * primary skill, same city") until the work is offered to them or they apply;
 * then it sees their name. On a rotation role it chooses who joins the group,
 * so it sees everyone in line. Contact details come with a yes.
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
  const rows: LineRow[] = opening.queue.map((entry, i) => {
    const m = members.get(entry.memberId);
    const full = view === "admin" || entry.state === "accepted";
    const decision = opening.decisions?.find((d) => d.memberId === entry.memberId);
    return {
      key: entry.memberId,
      name: m && full ? m.name : m && nameShown(opening, entry) ? m.name.split(" ")[0] : `Candidate ${i + 1}`,
      skills: m?.skills,
      approved: opening.rotation ? (decision?.accepted ?? null) : undefined,
      applied: opening.applicants?.some((a) => a.memberId === entry.memberId),
      tier: entry.tier,
      sameCity: entry.sameCity,
      state: entry.state,
      respondBy: entry.respondBy,
      contact: entry.state === "accepted" && m ? { email: m.email, phone: m.phone } : undefined,
      stintStart: entry.stintStart ?? null,
      stintEnd: entry.stintEnd ?? null,
      extra:
        entry.state === "accepted" && m && view === "employer" ? (
          <BuyoutControl member={m} employerId={opening.employerId} openingId={opening.id} role={opening.title} />
        ) : undefined,
    };
  });
  // The demo store answers with a result instead of an HTTP error; the messages match the API's.
  const onPass = async (reason: string) => {
    if (!platform.passOnNext(opening.id, opening.employerId, reason)) throw new Error("Nobody is next in line to pass on.");
  };
  const onEndStint = async () => {
    const result = platform.endStint(opening.id, opening.employerId);
    if (result === "none") throw new Error("No stint is under way on this role.");
    if (result === "already") throw new Error("This stint already ends today.");
  };
  const onDecide = async (memberId: string, accept: boolean, reason?: string) => {
    const result = platform.decideCandidate(opening.id, view === "admin" ? null : opening.employerId, memberId, accept, reason);
    if (result === "none") throw new Error("They are no longer in this line.");
    if (result === "booked") throw new Error("They have a stint booked. You can take them out of the group once it is over.");
  };
  return (
    <RotationLineView
      rows={rows}
      status={opening.status}
      requiredCredentials={opening.requiredCredentials}
      view={view}
      rotation={opening.rotation ?? null}
      openToAnyone={opening.openToAnyone ?? false}
      onPass={view === "employer" ? onPass : undefined}
      onEndStint={view === "employer" ? onEndStint : undefined}
      onDecide={onDecide}
    />
  );
}

/** One person in a line, ready to show: the caller decides what may be revealed. */
export type LineRow = {
  /** The member's id where the viewer may act on this person; anything unique otherwise. */
  key: string;
  /** Their name once it may be shown, otherwise "Candidate 2". */
  name: string;
  tier: number;
  sameCity: boolean;
  state: QueueState;
  respondBy: string | null;
  /** Shown once they said yes, where the viewer may see it. */
  contact?: { email: string; phone: string };
  /** Under an accepted row, such as the buyout control. */
  extra?: ReactNode;
  /** What they do, shown beside the match. */
  skills?: { title: string; years: number }[];
  /** On a rotation role: accepted into the group, turned down, or (null) waiting for the company to choose. */
  approved?: boolean | null;
  /** They asked to join this role's line. */
  applied?: boolean;
  /** The button that opens their resume, when there is one the viewer may see. */
  resume?: ReactNode;
  /** A booked stint on a rotation role, first and last day. */
  stintStart?: string | null;
  stintEnd?: string | null;
  /** Hired for good, so their work here is no longer the line's to end. */
  hired?: boolean;
};

/**
 * A rotation role's line in turn order: booked stints (soonest first), then
 * whoever holds the offer, then the accepted people in line. People still
 * waiting for the company to choose are listed apart, and finished and passed
 * entries go last. Mirrors rotationGroup in rotation.ts.
 */
function turnOrder(rows: LineRow[], today: string) {
  const booked = rows
    .filter((r) => r.state === "accepted" && (r.stintEnd ?? "") >= today)
    .sort((a, b) => (a.stintStart ?? "").localeCompare(b.stintStart ?? ""));
  const offered = rows.filter((r) => r.state === "offered");
  const waiting = rows.filter((r) => r.state === "waiting" && r.approved);
  const review = rows.filter((r) => r.state === "waiting" && !r.approved);
  const live = [...booked, ...offered, ...waiting];
  return { live, review, rest: rows.filter((r) => !live.includes(r) && !review.includes(r)) };
}

/** The line markup, whichever store the rows came from. */
export function RotationLineView({
  rows: allRows,
  status,
  requiredCredentials,
  view,
  rotation = null,
  openToAnyone = false,
  dates,
  onPass,
  onEndStint,
  onEndWork,
  onOfferAgain,
  onDecide,
}: {
  rows: LineRow[];
  status: OpeningStatus;
  requiredCredentials: string[];
  view: "employer" | "admin";
  /** Set for a rotation role: the line is shown in turn order, with the group marked. */
  rotation?: RotationPlan | null;
  /** Everyone matches equally, so the skill match says nothing and is left out. */
  openToAnyone?: boolean;
  /** The role's first and last day: what someone on a one-off line said yes to. */
  dates?: { start: string; end: string | null };
  /** Employer only: pass on the next person, with a reason for Job Rotator staff. */
  onPass?: (reason: string) => Promise<unknown>;
  /** Employer only: the stint under way finishes today. Left out where onEndWork covers it. */
  onEndStint?: () => Promise<unknown>;
  /** Employer only: end one person's work, call it off, or say they never came. */
  onEndWork?: (memberId: string, notStarted: boolean) => Promise<unknown>;
  /** Employer only: offer it again to whoever let their offer run out. */
  onOfferAgain?: () => Promise<unknown>;
  /** Rotation roles: accept someone into the group, or turn them down with a reason for Job Rotator staff. */
  onDecide?: (memberId: string, accept: boolean, reason?: string) => Promise<unknown>;
}) {
  const [all, setAll] = useState(false);
  const [allReview, setAllReview] = useState(false);
  const today = businessDay(new Date());
  // Once an opening is filled or closed, people still waiting were never needed.
  const settled = status === "filled" || status === "closed" ? allRows.filter((e) => e.state !== "waiting") : allRows;
  const order = rotation ? turnOrder(settled, today) : null;
  const queue = order ? [...order.live, ...order.rest] : settled;
  const groupEnds = order && rotation ? Math.min(rotation.groupSize, order.live.length) : 0;
  // A rotation always shows its whole group.
  const limit = Math.max(SHOWN, groupEnds);
  const rows = all ? queue : queue.slice(0, limit);
  const onStintNow = (r: LineRow) =>
    r.state === "accepted" && !!r.stintStart && r.stintStart <= today && (r.stintEnd ?? "") >= today;
  const underway = order?.live.find(onStintNow);
  const someoneNext = allRows.some((r) => r.state === "offered" || (r.state === "waiting" && (!rotation || r.approved)));
  const deciding = rotation && onDecide && (status === "open" || status === "paused") ? onDecide : undefined;
  const review = order?.review ?? [];
  const reviewShown = allReview ? review : review.slice(0, SHOWN);
  const missed = allRows.filter((r) => r.state === "expired").length;
  const controls =
    status === "open" && (onPass || onEndStint || onOfferAgain) ? (
      <LineControls
        missed={missed}
        nobodyLeft={!someoneNext && review.length === 0 && allRows.length > 0}
        onOfferAgain={missed > 0 ? onOfferAgain : undefined}
        onPass={someoneNext ? onPass : undefined}
        onEndStint={underway && underway.stintEnd !== today ? onEndStint : undefined}
        endingName={underway?.name}
      />
    ) : null;

  if (queue.length === 0 && review.length === 0) {
    return (
      <p className="rounded-xl bg-surface px-4 py-5 text-ink-soft">
        Nobody matches this opening yet. New members who fit join the line automatically.
      </p>
    );
  }

  return (
    <div>
      {rotation && (
        <p className="mb-3 flex flex-wrap items-center gap-2 text-sm text-ink-soft">
          <Chip tone="accent">
            <CalendarRange aria-hidden className="size-3.5" />
            Rotation group
          </Chip>
          {rotation.groupSize} people take turns, {rotation.stintWeeks}-week stints, one at a time.
        </p>
      )}
      {review.length > 0 && (
        <section aria-label="People to review" className="mb-6 rounded-xl border border-accent bg-accent-soft/40 p-4">
          <h4 className="font-medium text-fg">
            {review.length} {review.length === 1 ? "person" : "people"} to review
          </h4>
          <p className="mt-0.5 mb-3 text-sm text-ink-soft">
            Accept the people you want in the group. Turns are only offered to people you accept, starting with whoever has waited longest.
          </p>
          <ul className="flex flex-col gap-2">
            {reviewShown.map((entry) => (
              <li key={entry.key} className="rounded-xl border border-line bg-paper px-4 py-3">
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <span className="grid size-9 shrink-0 place-items-center rounded-full bg-surface text-fg">
                    <UserRound aria-hidden className="size-4" />
                  </span>
                  <div className="min-w-0 flex-1 basis-48">
                    <p className="flex flex-wrap items-center gap-2 font-medium text-fg">
                      {entry.name}
                      {entry.applied && <Chip tone="success">Applied</Chip>}
                    </p>
                    <RowFacts entry={entry} openToAnyone={openToAnyone} certified={requiredCredentials.length > 0} />
                  </div>
                </div>
                <div className="mt-3 flex flex-wrap items-center gap-2">
                  {deciding && <Decide entry={entry} onDecide={deciding} />}
                  {entry.resume ?? <span className="text-sm text-mute">No resume added</span>}
                </div>
              </li>
            ))}
          </ul>
          {review.length > SHOWN && (
            <button
              type="button"
              onClick={() => setAllReview((v) => !v)}
              className="mt-3 text-sm font-medium text-fg underline decoration-line-strong underline-offset-4 hover:decoration-ink"
            >
              {allReview ? "Show fewer" : `Show all ${review.length}`}
            </button>
          )}
        </section>
      )}
      {order && review.length > 0 && order.live.length === 0 && (
        <p className="mb-2 rounded-xl bg-surface px-4 py-4 text-ink-soft">Nobody is in the group yet, so no turn has been offered.</p>
      )}
      <ol className="flex flex-col gap-2">
        {rows.map((entry, i) => {
          const stintOver = entry.state === "accepted" && !!entry.stintEnd && entry.stintEnd < today;
          const done = entry.state === "declined" || entry.state === "expired" || entry.state === "skipped" || stintOver;
          const onStint = onStintNow(entry);
          const work = rotation ? entry.stintStart && { start: entry.stintStart, end: entry.stintEnd ?? null } : dates;
          const ending = onEndWork && entry.state === "accepted" && !stintOver && !entry.hired && work;
          return (
            <li key={entry.key}>
              {order && i > 0 && i === groupEnds && i < order.live.length && (
                <p className="mt-2 mb-1 text-sm font-medium text-ink-soft">In line for a place in the group</p>
              )}
              {order && i > 0 && i === order.live.length && (
                <p className="mt-2 mb-1 text-sm font-medium text-ink-soft">Earlier this round</p>
              )}
              <div
                className={cn(
                  "flex flex-wrap items-center gap-x-4 gap-y-2 rounded-xl border px-4 py-3 transition-colors",
                  entry.state === "offered" && "border-accent bg-accent-soft/50",
                  entry.state === "accepted" && !done && "border-success/30 bg-[#e6f4ec]/60",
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
                  <p className={cn("font-medium", done ? "text-mute line-through decoration-1" : "text-fg")}>{entry.name}</p>
                  <RowFacts entry={entry} openToAnyone={openToAnyone} certified={requiredCredentials.length > 0} />
                  {entry.stintStart && entry.state === "accepted" && (
                    <p className="mt-1 inline-flex items-center gap-1.5 text-sm font-medium text-fg">
                      <CalendarRange aria-hidden className="size-3.5" />
                      {onStint ? "On a stint now" : done ? "Stint worked" : "Next stint"}:{" "}
                      {dateRange(entry.stintStart, entry.stintEnd ?? null)}
                    </p>
                  )}
                  {entry.contact && (
                    <p className="mt-2 flex flex-wrap gap-x-4 gap-y-1 text-sm text-fg">
                      <a href={`mailto:${entry.contact.email}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                        <Mail aria-hidden className="size-3.5" />
                        {entry.contact.email}
                      </a>
                      {entry.contact.phone && (
                        <a href={`tel:${entry.contact.phone.replace(/\s/g, "")}`} className="inline-flex items-center gap-1.5 underline-offset-4 hover:underline">
                          <Phone aria-hidden className="size-3.5" />
                          {entry.contact.phone}
                        </a>
                      )}
                    </p>
                  )}
                  {(entry.resume || ending || (deciding && canChange(entry, today))) && (
                    <div className="mt-3 flex flex-wrap items-center gap-2">
                      {entry.resume}
                      {ending && <EndWork name={entry.name} {...ending} today={today} onEnd={(notStarted) => onEndWork(entry.key, notStarted)} />}
                      {deciding && canChange(entry, today) && <Decide entry={entry} onDecide={deciding} />}
                    </div>
                  )}
                  {entry.hired && (
                    <p className="mt-2">
                      <Chip tone="ink">Hired permanently</Chip>
                    </p>
                  )}
                  {entry.extra && <div className="mt-3">{entry.extra}</div>}
                </div>
                {entry.approved === false ? <Chip tone="outline">Not in the group</Chip> : <QueueStateChip state={entry.state} />}
              </div>
            </li>
          );
        })}
      </ol>
      {queue.length > limit ? (
        <button
          type="button"
          onClick={() => setAll((v) => !v)}
          className="mt-3 text-sm font-medium text-fg underline decoration-line-strong underline-offset-4 hover:decoration-ink"
        >
          {all ? "Show fewer" : `Show all ${queue.length} in line`}
        </button>
      ) : null}
      {controls}
      <p className="mt-4 flex items-start gap-2 text-sm text-mute">
        <Info aria-hidden className="mt-0.5 size-3.5 shrink-0" />
        {rotation
          ? view === "employer"
            ? "You choose who joins the group. Turns then go to whoever has waited longest since their last stint, and after a stint that person goes to the back of the line. Everyone here has signed the member agreement."
            : "The company chooses the group. Turn order: longest wait since the last stint or joining, then application date, then join date. Membership plan never changes a place."
          : view === "employer"
            ? "The order is set by skill match, then city, then who has waited longest. Everyone here has signed the member agreement. You see a name and resume once someone is offered the work or applies, and their phone and email once they say yes."
            : "Order: skill match, then city, then longest wait, then join date. Membership plan never changes a place."}
      </p>
    </div>
  );
}

/** Whether the company can still change its mind about someone already in the list: not while they have a stint booked. */
function canChange(entry: LineRow, today: string) {
  return entry.approved != null && !(entry.state === "accepted" && (entry.stintEnd ?? "") >= today);
}

/** The line under a name: what they do, how they match, where they are, and when an answer is due. */
function RowFacts({ entry, openToAnyone, certified }: { entry: LineRow; openToAnyone: boolean; certified: boolean }) {
  const skills = (entry.skills ?? []).map((k) => `${k.title}, ${k.years} ${k.years === 1 ? "year" : "years"}`).join(" · ");
  return (
    <>
      {skills && <p className="mt-0.5 text-sm text-fg">{skills}</p>}
      <p className="mt-0.5 flex flex-wrap items-center gap-x-2 text-sm text-ink-soft">
        {!openToAnyone && (
          <>
            <span>{TIER_LABELS[entry.tier] ?? TIER_LABELS[0]}</span>
            <span aria-hidden>·</span>
          </>
        )}
        <span className="inline-flex items-center gap-1">
          <MapPin aria-hidden className="size-3.5" />
          {entry.sameCity ? "Same city" : "Will travel"}
        </span>
        {certified && (
          <>
            <span aria-hidden>·</span>
            <span className="inline-flex items-center gap-1">
              <BadgeCheck aria-hidden className="size-3.5" />
              Certificates on their profile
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
    </>
  );
}

/**
 * The company's answer on one person: accept them into the group, or say no
 * with a reason. Someone already decided on gets the one button that changes it.
 */
function Decide({ entry, onDecide }: { entry: LineRow; onDecide: (memberId: string, accept: boolean, reason?: string) => Promise<unknown> }) {
  const [asking, setAsking] = useState(false);
  const { save, busy, busyWith, error, setError } = useSave();

  async function decide(accept: boolean, reason?: string) {
    const worked = await save(() => onDecide(entry.key, accept, reason), {
      key: accept ? "accept" : "turn-down",
      done: accept ? `${entry.name} is in the group.` : `${entry.name} is not in the group.`,
    });
    if (worked) setAsking(false);
  }

  return (
    <>
      {entry.approved !== true && (
        <Button size="sm" busy={busyWith === "accept"} disabled={busy} aria-label={`Accept ${entry.name} into the group`} onClick={() => void decide(true)}>
          <Check aria-hidden className="size-3.5" />
          {entry.approved === false ? "Accept after all" : "Accept"}
        </Button>
      )}
      {entry.approved !== false && (
        <Button
          size="sm"
          variant="ghost"
          disabled={busy}
          aria-expanded={asking}
          aria-label={entry.approved ? `Take ${entry.name} out of the group` : `Do not accept ${entry.name}`}
          onClick={() => {
            setError("");
            setAsking((v) => !v);
          }}
        >
          {entry.approved ? "Take out of the group" : "Not for this group"}
        </Button>
      )}
      {asking && (
        <ReasonForm
          label={`Why is ${entry.name} not right for this group?`}
          submit="Save"
          busy={busy}
          error={error}
          onSubmit={(reason) => void decide(false, reason)}
          onCancel={() => setAsking(false)}
        />
      )}
      {error && !asking && (
        <div className="w-full">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </>
  );
}

/** A written reason that only Job Rotator staff read, for passing on someone or turning them down. */
function ReasonForm({
  label,
  submit,
  busy,
  error,
  onSubmit,
  onCancel,
}: {
  label: string;
  submit: string;
  busy: boolean;
  /** The server's message, when the last try failed. */
  error: string;
  onSubmit: (reason: string) => void;
  onCancel: () => void;
}) {
  const [reason, setReason] = useState("");
  const [short, setShort] = useState(false);

  function send(e: FormEvent) {
    e.preventDefault();
    const clean = reason.trim();
    const bad = clean.length < 10 || clean.length > 500;
    setShort(bad);
    if (!bad) onSubmit(clean);
  }

  return (
    <form noValidate onSubmit={send} className="mt-1 flex w-full animate-rise flex-col gap-3 rounded-xl bg-surface p-4">
      <Textarea
        label={label}
        hint="Job Rotator staff read every reason. The person never sees it."
        value={reason}
        onChange={(e) => setReason(e.target.value)}
        rows={3}
        maxLength={500}
        error={short ? "Write a reason, in 10 to 500 characters." : undefined}
      />
      {error && <FormMessage status="error" message={error} />}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" size="sm" busy={busy}>
          {busy ? "Saving..." : submit}
        </Button>
        <Button size="sm" variant="ghost" onClick={onCancel} disabled={busy}>
          Cancel
        </Button>
      </div>
    </form>
  );
}

/**
 * The employer's levers on a line: pass on the next person (with a reason
 * Job Rotator staff read), offer it again to whoever missed it, and end the
 * stint under way. Each opens inline,
 * says so in a toast when it worked and shows the server's message if not.
 */
function LineControls({
  missed,
  nobodyLeft,
  onOfferAgain,
  onPass,
  onEndStint,
  endingName,
}: {
  /** How many people let their offer run out. */
  missed: number;
  /** Everyone has answered, been passed over or let it run out. */
  nobodyLeft: boolean;
  onOfferAgain?: () => Promise<unknown>;
  onPass?: (reason: string) => Promise<unknown>;
  onEndStint?: () => Promise<unknown>;
  endingName?: string;
}) {
  const [open, setOpen] = useState<"pass" | "end" | null>(null);
  const { save, busy, error, setError } = useSave();

  if (!onPass && !onEndStint && !onOfferAgain && !nobodyLeft) return null;

  function toggle(which: "pass" | "end") {
    setOpen((v) => (v === which ? null : which));
    setError("");
  }

  async function run(action: () => Promise<unknown>, done: string) {
    if (await save(action, { done })) setOpen(null);
  }

  return (
    <div className="mt-4 border-t border-line pt-4">
      {nobodyLeft && (
        <p className="mb-3 text-sm text-ink-soft">
          Nobody else is in line right now. New members who fit join it by themselves
          {onOfferAgain && `, and you can offer it again to the ${missed === 1 ? "person" : `${missed} people`} who missed it`}.
        </p>
      )}
      <div className="flex flex-wrap gap-2">
        {onOfferAgain && (
          <Button
            size="sm"
            variant={nobodyLeft ? "primary" : "outline"}
            busy={busy && open === null}
            disabled={busy}
            onClick={() => void run(onOfferAgain, missed === 1 ? "Offered again to the person who missed it." : `Back in line for the ${missed} people who missed it.`)}
          >
            <RotateCcw aria-hidden className="size-3.5" />
            Offer it again ({missed} missed it)
          </Button>
        )}
        {onPass && (
          <Button size="sm" variant="outline" aria-expanded={open === "pass"} onClick={() => toggle("pass")}>
            <SkipForward aria-hidden className="size-3.5" />
            Pass on the next person
          </Button>
        )}
        {onEndStint && (
          <Button size="sm" variant="outline" aria-expanded={open === "end"} onClick={() => toggle("end")}>
            <Square aria-hidden className="size-3.5" />
            End stint early
          </Button>
        )}
      </div>

      {open === "pass" && onPass && (
        <div className="mt-3">
          <ReasonForm
            label="Why are you passing?"
            submit="Pass and offer the next person"
            busy={busy}
            error={error}
            onSubmit={(reason) => void run(() => onPass(reason), "Passed. The next person in line has been offered it.")}
            onCancel={() => toggle("pass")}
          />
        </div>
      )}

      {open === "end" && onEndStint && (
        <div className="mt-3 flex animate-rise flex-col gap-3 rounded-xl bg-surface p-4">
          <p className="text-sm text-fg">
            {endingName ? `${endingName}'s` : "Their"} stint ends today, and they are free from tomorrow. We tell them, and offer the rest to the next person in line.
          </p>
          <div className="flex flex-wrap gap-2">
            <Button size="sm" busy={busy} onClick={() => void run(onEndStint, `${endingName ? `${endingName}'s` : "The"} stint ends today.`)}>
              {busy ? "Ending..." : "Yes, end it today"}
            </Button>
            <Button size="sm" variant="ghost" onClick={() => toggle("end")} disabled={busy}>
              Cancel
            </Button>
          </div>
        </div>
      )}

      {error && open !== "pass" && (
        <div className="mt-3">
          <FormMessage status="error" message={error} />
        </div>
      )}
    </div>
  );
}
