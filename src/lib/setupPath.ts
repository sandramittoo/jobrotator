/**
 * Where someone who is signed in but has no profile yet goes to make one.
 * The page they were heading for says which kind they want; when it does not,
 * /signup lets them choose.
 */
export function setupPath(next: string | null | undefined): "/join" | "/register" | "/signup" {
  const path = (next ?? "").split(/[?#]/)[0].replace(/\/+$/, "");
  if (path === "/hire" || path === "/register") return "/register";
  if (path === "/account" || path === "/join") return "/join";
  return "/signup";
}
