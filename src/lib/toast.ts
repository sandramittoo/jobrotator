/**
 * Short notices that something worked (or did not), from anywhere in the
 * site: toast("Profile saved."). <Toaster/> in the layout shows them, one at a
 * time per message, above whatever is open.
 */
export type Toast = { id: number; tone: "success" | "error"; text: string };

/** How long one stays: long enough to read, longer for a problem. */
const STAYS_MS = { success: 4500, error: 8000 };
/** More than this at once is noise, so the oldest goes. */
const MOST = 3;

const NONE: Toast[] = [];
let shown: Toast[] = NONE;
let nextId = 1;
const listeners = new Set<() => void>();
const timers = new Map<number, ReturnType<typeof setTimeout>>();

function set(next: Toast[]) {
  shown = next;
  listeners.forEach((l) => l());
}

function wait(t: Toast) {
  clearTimeout(timers.get(t.id));
  timers.set(t.id, setTimeout(() => dismissToast(t.id), STAYS_MS[t.tone]));
}

function show(tone: Toast["tone"], text: string) {
  // The same news again restarts its clock rather than stacking up.
  for (const same of shown.filter((t) => t.text === text)) dismissToast(same.id);
  const t: Toast = { id: nextId++, tone, text };
  for (const old of shown.slice(0, Math.max(0, shown.length + 1 - MOST))) dismissToast(old.id);
  set([...shown, t]);
  wait(t);
}

export function toast(text: string) {
  // It worked this time, so what went wrong before is old news.
  for (const old of shown.filter((t) => t.tone === "error")) dismissToast(old.id);
  show("success", text);
}

/** For a problem whose own message could be off screen. */
export function toastError(text: string) {
  show("error", text);
}

export function dismissToast(id: number) {
  clearTimeout(timers.get(id));
  timers.delete(id);
  if (shown.some((t) => t.id === id)) set(shown.filter((t) => t.id !== id));
}

/** While someone is reading (pointer or keyboard on them), none goes away. */
export function holdToasts() {
  timers.forEach(clearTimeout);
}

export function releaseToasts() {
  shown.forEach(wait);
}

export function subscribeToasts(onChange: () => void) {
  listeners.add(onChange);
  return () => {
    listeners.delete(onChange);
  };
}

export const currentToasts = () => shown;
export const noToasts = () => NONE;
