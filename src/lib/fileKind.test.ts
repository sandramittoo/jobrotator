import { expect, it } from "vitest";
import { downloadName, fileKind } from "./fileKind";

const file = (...parts: (string | number[])[]) => new Blob(parts.map((p) => (typeof p === "string" ? p : new Uint8Array(p))));

it("knows a file by its own bytes", async () => {
  expect(await fileKind(file("%PDF-1.7\n"))).toBe("pdf");
  expect(await fileKind(file("\n\n%PDF-1.4"))).toBe("pdf");
  expect(await fileKind(file([0x50, 0x4b, 3, 4], "rest"))).toBe("docx");
  expect(await fileKind(file([0xff, 0xd8, 0xff, 0xe0]))).toBe("image");
  expect(await fileKind(file([0x89, 0x50, 0x4e, 0x47]))).toBe("image");
});

it("does not guess at anything else", async () => {
  expect(await fileKind(file("<html><script>"))).toBeNull();
  expect(await fileKind(file(""))).toBeNull();
});

it("gives a download the right ending once", () => {
  expect(downloadName("Ana's resume", "pdf", "application/pdf")).toBe("Ana's resume.pdf");
  expect(downloadName("My CV.PDF", "pdf", "application/pdf")).toBe("My CV.PDF");
  expect(downloadName("card.jpeg", "image", "image/jpeg")).toBe("card.jpeg");
  expect(downloadName("a/b: proof", "image", "image/png")).toBe("a b proof.png");
  expect(downloadName("mystery", null, "")).toBe("mystery");
});
