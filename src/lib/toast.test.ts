import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { currentToasts, dismissToast, holdToasts, releaseToasts, toast, toastError } from "./toast";

const texts = () => currentToasts().map((t) => t.text);

beforeEach(() => vi.useFakeTimers());
afterEach(() => {
  currentToasts().forEach((t) => dismissToast(t.id));
  vi.useRealTimers();
});

it("shows a notice and takes it away again, a problem later than good news", () => {
  toast("Saved.");
  toastError("That did not work.");
  expect(currentToasts().map((t) => t.tone)).toEqual(["success", "error"]);
  vi.advanceTimersByTime(5000);
  expect(texts()).toEqual(["That did not work."]);
  vi.advanceTimersByTime(4000);
  expect(texts()).toEqual([]);
});

it("shows the same news once, and never more than three at a time", () => {
  toast("Saved.");
  toast("Saved.");
  expect(texts()).toEqual(["Saved."]);
  ["One.", "Two.", "Three."].forEach(toast);
  expect(texts()).toEqual(["One.", "Two.", "Three."]);
});

it("waits while someone is reading", () => {
  toast("Saved.");
  holdToasts();
  vi.advanceTimersByTime(60_000);
  expect(texts()).toEqual(["Saved."]);
  releaseToasts();
  vi.advanceTimersByTime(5000);
  expect(texts()).toEqual([]);
});

it("clears an old problem once something has worked", () => {
  toastError("Not saved yet.");
  toast("Profile saved.");
  expect(texts()).toEqual(["Profile saved."]);
});
