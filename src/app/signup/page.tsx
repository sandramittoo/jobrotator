import { ArrowRight, Briefcase, UserRound } from "lucide-react";
import type { Metadata } from "next";
import Link from "next/link";
import { AuthHeading, AuthLayout } from "@/components/auth/AuthLayout";
import { PageTransition } from "@/components/ui/PageTransition";

export const metadata: Metadata = {
  title: "Create an account",
  description:
    "Join Job Rotator to find work that fits your life, or register your company to hire with the rotation.",
  alternates: { canonical: "/signup" },
};

const CHOICES = [
  {
    href: "/join",
    icon: UserRound,
    title: "I am looking for work",
    body: "Create a profile with up to three skills and your certificates. Join the line for every opening that fits.",
    cta: "Create your profile",
  },
  {
    href: "/register",
    icon: Briefcase,
    title: "I am hiring",
    body: "Register your company, post openings and get same-day cover when someone is away.",
    cta: "Register your company",
  },
];

export default function SignUpPage() {
  return (
    <PageTransition>
      <AuthLayout>
        <AuthHeading eyebrow="Get started" title="Create an account">
          Choose how you will use Job Rotator. It takes a few minutes.
        </AuthHeading>
        <ul className="mt-8 flex flex-col gap-3">
          {CHOICES.map((c) => (
            <li key={c.href}>
              <Link
                href={c.href}
                className="group flex items-start gap-4 rounded-[1rem] border border-line bg-paper p-5 transition-[border-color,box-shadow,transform] duration-200 hover:-translate-y-0.5 hover:border-ink hover:shadow-lift"
              >
                <span className="grid size-12 shrink-0 place-items-center rounded-xl bg-ink text-paper">
                  <c.icon aria-hidden className="size-5" />
                </span>
                <span className="min-w-0 flex-1">
                  <span className="block font-display text-xl font-bold tracking-[-0.03em] text-fg">
                    {c.title}
                  </span>
                  <span className="mt-1 block text-sm leading-relaxed text-ink-soft">
                    {c.body}
                  </span>
                  <span className="mt-3 inline-flex items-center gap-1.5 font-medium text-ink">
                    {c.cta}
                    <ArrowRight
                      aria-hidden
                      className="size-4 transition-transform group-hover:translate-x-1"
                    />
                  </span>
                </span>
              </Link>
            </li>
          ))}
        </ul>
        <p className="mt-8 text-center text-ink-soft">
          Already have an account?{" "}
          <Link
            href="/signin"
            className="font-medium text-ink underline underline-offset-4"
          >
            Sign in
          </Link>
        </p>
      </AuthLayout>
    </PageTransition>
  );
}
