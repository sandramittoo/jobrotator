import { clerkMiddleware } from "@clerk/nextjs/server";
import { NextResponse, type NextMiddleware } from "next/server";
import { clerkEnabled } from "@/lib/authMode";

/**
 * The dashboards: signed-out visitors are sent to /signin and brought back
 * after. This is only the first check; the API checks the token and role on
 * every call, so nothing private depends on this path match.
 */
const DASHBOARDS = ["/account", "/hire", "/admin"];
const isDashboard = (path: string) => DASHBOARDS.some((d) => path === d || path.startsWith(`${d}/`));

const withClerk = clerkMiddleware(async (auth, req) => {
  if (!isDashboard(req.nextUrl.pathname)) return;
  const { userId } = await auth();
  if (userId) return;
  const to = new URL("/signin", req.url);
  to.searchParams.set("next", req.nextUrl.pathname + req.nextUrl.search);
  return NextResponse.redirect(to);
});

// Demo mode (or no Clerk key): every request passes straight through, as before.
const passThrough: NextMiddleware = () => NextResponse.next();

export default clerkEnabled ? withClerk : passThrough;

export const config = {
  matcher: [
    // Every page, but not Next internals or static files.
    "/((?!_next|[^?]*\\.(?:html?|css|js(?!on)|jpe?g|webp|png|gif|svg|ttf|woff2?|ico|csv|docx?|xlsx?|zip|webmanifest|txt)).*)",
    // API routes too, so Clerk can read the session there later.
    "/(api|trpc)(.*)",
  ],
};
