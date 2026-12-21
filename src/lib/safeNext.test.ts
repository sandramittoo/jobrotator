import { describe, expect, it } from "vitest";
import { safeNext } from "./safeNext";

describe("safeNext", () => {
  it.each([
    ["/account", "/account"],
    ["/jobs?q=cook#top", "/jobs?q=cook#top"],
    ["/admin/../account", "/account"],
  ])("keeps %s", (next, kept) => {
    expect(safeNext(next)).toBe(kept);
  });

  it.each([
    null,
    "",
    "account",
    "https://evil.com",
    "//evil.com",
    "/\\evil.com",
    "/\t/evil.com",
    "/\n/evil.com",
    "/\\\t\\evil.com",
    "javascript:alert(1)",
  ])("refuses %j", (next) => {
    expect(safeNext(next)).toBeNull();
  });

  it("keeps an encoded tab as plain text in the path, which stays on this site", () => {
    // URLSearchParams has already decoded the query, so "%09" arrives as a tab and is refused above;
    // left encoded it is just characters in a path.
    expect(safeNext("/%09/evil.com")).toBe("/%09/evil.com");
  });
});
