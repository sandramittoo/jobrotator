"use client";

import { ArrowRight, UserRound } from "lucide-react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { useAccount } from "./useAccount";

/** Pages that already ask for the profile themselves. */
const ASKS_ALREADY = ["/signin", "/signup", "/join", "/register", "/account", "/hire", "/admin"];

/**
 * Shown on every other page to someone who is signed in but has no profile
 * yet: they pressed Google and wandered off, or left halfway. Without it the
 * site looks finished to them while no one can offer them work.
 */
export function ProfileReminder() {
  const me = useAccount();
  const pathname = usePathname();
  if (!me.ready || !me.signedIn || me.role || me.error || ASKS_ALREADY.includes(pathname)) return null;
  return (
    <aside aria-label="Finish your profile" className="animate-rise border-b border-line bg-accent-soft">
      <div className="mx-auto flex w-full max-w-[1320px] flex-wrap items-center justify-between gap-x-6 gap-y-2 px-5 py-3 text-sm sm:px-8">
        <p className="flex items-center gap-2.5 text-fg">
          <UserRound aria-hidden className="size-4 shrink-0 text-ink" />
          <span>
            <strong className="font-semibold">You are signed in, but you have no profile yet.</strong> It takes a few minutes, and
            nobody can offer you work or fill your roles until it is done.
          </span>
        </p>
        <Link href="/signup" className="inline-flex shrink-0 items-center gap-1.5 font-semibold text-ink underline-offset-4 hover:underline">
          Set up your profile
          <ArrowRight aria-hidden className="size-4" />
        </Link>
      </div>
    </aside>
  );
}
