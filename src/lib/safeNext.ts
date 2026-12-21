const BASE = "https://jobrotator.invalid";

/**
 * Only same-site paths are followed after sign in. The address is read the
 * way a browser reads it, so every trick that turns "/..." into another site
 * fails the same check: "//evil.com", "/\evil.com", and tabs or newlines that
 * browsers strip ("/\t/evil.com" becomes "//evil.com"). Returns the path,
 * query and hash on this site, or null.
 */
export function safeNext(next: string | null | undefined): string | null {
  if (!next || !next.startsWith("/")) return null;
  // Control characters have no place in a path; browsers drop some of them silently.
  if (/[\u0000-\u001f\u007f]/.test(next)) return null;
  let url: URL;
  try {
    url = new URL(next, BASE);
  } catch {
    return null;
  }
  if (url.origin !== BASE) return null;
  const path = `${url.pathname}${url.search}${url.hash}`;
  // Belt and braces: what we hand the router must itself start with a single slash.
  return path.startsWith("//") || path.startsWith("/\\") ? null : path;
}
