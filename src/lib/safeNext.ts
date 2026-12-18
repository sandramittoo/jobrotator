/**
 * Only same-site paths are followed after sign in. "//evil.com" and
 * "/\evil.com" are both rejected: browsers read a backslash after the first
 * slash as a second slash, which makes either one a link to another site.
 */
export function safeNext(next: string | null | undefined): string | null {
  if (!next || !next.startsWith("/")) return null;
  if (next[1] === "/" || next[1] === "\\") return null;
  return next;
}
