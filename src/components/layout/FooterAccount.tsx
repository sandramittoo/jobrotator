"use client";

import { ArrowUpRight } from "lucide-react";
import Link from "next/link";
import { ROLE_HOME, useAccount } from "@/components/auth/useAccount";
import { Button } from "@/components/ui/Button";

const SIGNED_OUT = [
  { href: "/signin", label: "Sign in" },
  { href: "/join", label: "Create your profile" },
  { href: "/register", label: "Register your company" },
];

/** Their own dashboard once someone has a profile; null for everyone else, who still has one to make. */
function useDashboard() {
  const { role } = useAccount();
  return role ? ROLE_HOME[role] : null;
}

/** The two buttons above the footer. Someone with a profile is not asked to create one again. */
export function FooterButtons() {
  const dashboard = useDashboard();
  return (
    <div className="mt-7 flex flex-wrap gap-2.5">
      <Button href={dashboard ?? "/join"}>
        {dashboard ? "Go to your dashboard" : "Create your profile"}
        <ArrowUpRight aria-hidden className="size-4" />
      </Button>
      <Button href={dashboard ? "/jobs" : "/register"} variant="outline">
        {dashboard ? "See open jobs" : "Post an opening"}
      </Button>
    </div>
  );
}

export function FooterAccountLinks() {
  const dashboard = useDashboard();
  const links = dashboard ? [{ href: dashboard, label: "Your dashboard" }] : SIGNED_OUT;
  return (
    <ul className="mt-2 space-y-2">
      {links.map((link) => (
        <li key={link.href}>
          <Link
            href={link.href}
            className="inline-flex items-center gap-1.5 text-base text-paper/80 decoration-1 underline-offset-4 hover:text-paper hover:underline"
          >
            {link.label}
            <ArrowUpRight aria-hidden className="size-3.5" />
          </Link>
        </li>
      ))}
    </ul>
  );
}
