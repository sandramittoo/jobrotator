import { CalendarCheck, CalendarClock } from "lucide-react";
import { Button } from "@/components/ui/Button";
import { cn } from "@/lib/format";
import { everyoneBy, fullDate, secondStart, turnsBy } from "@/lib/platform/turns";

/**
 * Under a rotation's dates: how many of the group get a turn before it ends,
 * and a button for the end date that gives everyone one.
 */
export function TurnsNote({
  start,
  end,
  stintWeeks,
  groupSize,
  onEnd,
}: {
  start: string;
  /** "" while no end date is chosen, null when the role has none. */
  end: string | null;
  stintWeeks: number;
  groupSize: number;
  onEnd: (end: string) => void;
}) {
  if (!start) return null;
  const all = everyoneBy(start, stintWeeks, groupSize);
  const { turns, lastDays } = end ? turnsBy(start, end, stintWeeks) : { turns: 0, lastDays: 0 };
  const enough = end === null || turns >= groupSize;
  const short = lastDays < 7 * stintWeeks ? ` The last turn is cut short, to ${lastDays} ${lastDays === 1 ? "day" : "days"}.` : "";

  const says =
    end === null
      ? `With no end date, turns keep going and all ${groupSize} people get one.`
      : turns >= groupSize
        ? `All ${groupSize} people get a turn by ${fullDate(end)}.${turns === groupSize ? short : ""}`
        : turns > 1
          ? `${turns} of the ${groupSize} people get a turn by ${fullDate(end)}.${short}`
          : turns === 1
            ? `Only one person gets a turn by ${fullDate(end)}. A second could start on ${fullDate(secondStart(start, stintWeeks))}.`
            : `Turns run back to back, ${stintWeeks} weeks each. All ${groupSize} people have had one by ${fullDate(all)}.`;

  const Icon = enough ? CalendarCheck : CalendarClock;
  return (
    <div
      aria-live="polite"
      className={cn(
        "flex flex-wrap items-center gap-x-4 gap-y-3 rounded-xl px-4 py-3 text-sm sm:col-span-2",
        enough ? "bg-surface text-fg" : "bg-accent-soft/60 text-fg",
      )}
    >
      <Icon aria-hidden className="size-5 shrink-0 text-ink" />
      <p className="min-w-52 flex-1">{says}</p>
      {!enough && (
        <Button size="sm" variant="outline" onClick={() => onEnd(all)}>
          {turns > 0 ? `Give everyone a turn: end ${fullDate(all)}` : `End it on ${fullDate(all)}`}
        </Button>
      )}
    </div>
  );
}
