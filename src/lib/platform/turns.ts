import { addDays } from "./rotation";

/** The first day a second person could start: a rotation has to run at least until then. */
export const secondStart = (start: string, stintWeeks: number) => addDays(start, 7 * stintWeeks);

/** The day the last person in the group finishes, when everyone gets a full turn. */
export const everyoneBy = (start: string, stintWeeks: number, groupSize: number) => addDays(start, 7 * stintWeeks * groupSize - 1);

/** How many people get a turn by the end date, back to back. The last turn may be cut short: `lastDays` is how long it runs. */
export function turnsBy(start: string, end: string, stintWeeks: number) {
  const days = Math.round((Date.parse(end) - Date.parse(start)) / 86_400_000) + 1;
  if (!(days > 0)) return { turns: 0, lastDays: 0 };
  const stint = 7 * stintWeeks;
  return { turns: Math.ceil(days / stint), lastDays: days % stint || stint };
}

/** "Jan 9, 2027", as the API writes dates in its messages. */
export const fullDate = (day: string) =>
  new Date(`${day}T00:00:00Z`).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric", timeZone: "UTC" });
