import { describe, expect, it } from "vitest";
import { plainSymbols } from "./wordSymbols";

describe("plainSymbols", () => {
  it("turns Word's own bullets and ticks into ordinary characters", () => {
    expect(plainSymbols('content: "\uf0b7\\9"')).toBe('content: "•\\9"');
    expect(plainSymbols("\uf0fc Food Handler \uf0a7")).toBe("✓ Food Handler ▪");
  });

  it("leaves everything else alone", () => {
    expect(plainSymbols("Café, 2023 – 2026 • 日本")).toBe("Café, 2023 – 2026 • 日本");
  });
});
