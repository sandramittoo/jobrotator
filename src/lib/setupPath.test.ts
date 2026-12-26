import { expect, test } from "vitest";
import { setupPath } from "./setupPath";

test.each([
  ["/hire", "/register"],
  ["/hire?welcome=1", "/register"],
  ["/register", "/register"],
  ["/account", "/join"],
  ["/account/#line-title", "/join"],
  ["/join", "/join"],
  ["/admin", "/signup"],
  ["/hired", "/signup"],
  ["", "/signup"],
  [null, "/signup"],
])("someone with no profile heading for %s is sent to %s", (next, to) => {
  expect(setupPath(next)).toBe(to);
});
