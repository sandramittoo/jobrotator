/**
 * Word draws bullets and ticks with its Symbol and Wingdings fonts, which
 * phones and most browsers do not have: each one would show as an empty box.
 * These are the same marks as ordinary characters.
 */
const MARKS: Record<string, string> = {
  "\uf0a7": "▪",
  "\uf06e": "■",
  "\uf0a8": "◻",
  "\uf06f": "◻",
  "\uf0d8": "➢",
  "\uf0e0": "→",
  "\uf0e8": "→",
  "\uf0fc": "✓",
  "\uf0fe": "☑",
  "\uf076": "❖",
  "\uf02d": "–",
  "\uf02a": "✉",
  "\uf028": "☎",
  "\uf029": "☎",
};

/** Any other private mark becomes a plain bullet, which is what nearly all of them are. */
export function plainSymbols(text: string) {
  return text.replace(/[\uf020-\uf0ff]/g, (mark) => MARKS[mark] ?? "•");
}
