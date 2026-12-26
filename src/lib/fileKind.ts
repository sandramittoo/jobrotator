/** What the site can show without leaving it: the kinds of file it lets people upload, and its own receipts. */
export type FileKind = "pdf" | "docx" | "image";

const starts = (bytes: Uint8Array, ...magic: number[]) => magic.every((b, i) => bytes[i] === b);

/** Read from the file's own first bytes, not from its name or what the server called it. Null when it is none of these. */
export async function fileKind(file: Blob): Promise<FileKind | null> {
  const head = new Uint8Array(await file.slice(0, 1024).arrayBuffer());
  // A PDF may have a few stray bytes before its header.
  if (new TextDecoder("latin1").decode(head).includes("%PDF-")) return "pdf";
  if (starts(head, 0x50, 0x4b, 0x03, 0x04)) return "docx";
  if (starts(head, 0xff, 0xd8, 0xff) || starts(head, 0x89, 0x50, 0x4e, 0x47)) return "image";
  return null;
}

/** "Ana's resume" and a PDF as "Ana's resume.pdf", without doubling an ending that is already there. */
export function downloadName(name: string, kind: FileKind | null, type: string) {
  const ending = kind === "image" ? (type === "image/png" ? "png" : "jpg") : kind;
  // Not allowed in a file name on every system.
  const clean = name.replace(/[\\/:*?"<>|]+/g, " ").replace(/\s+/g, " ").trim() || "File";
  if (!ending || clean.toLowerCase().endsWith(`.${ending}`) || (ending === "jpg" && /\.jpeg$/i.test(clean))) return clean;
  return `${clean}.${ending}`;
}
