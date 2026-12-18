import { expect, test } from "@playwright/test";
import { safeNext } from "../../src/lib/safeNext";

test.describe("safeNext", () => {
  for (const ok of ["/account", "/hire?welcome=1", "/jobs/abc#top", "/"]) {
    test(`keeps the same-site path ${ok}`, () => {
      expect(safeNext(ok)).toBe(ok);
    });
  }

  for (const bad of [
    "//evil.com",
    "/\\evil.com",
    "/\\/evil.com",
    "https://evil.com",
    "evil.com",
    "\\\\evil.com",
    "",
    null,
    undefined,
  ]) {
    test(`rejects ${JSON.stringify(bad)}`, () => {
      expect(safeNext(bad)).toBeNull();
    });
  }
});
