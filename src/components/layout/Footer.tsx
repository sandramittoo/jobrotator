import {
  ArrowUp,
  ArrowUpRight,
  ChevronDown,
  Mail,
  MapPin,
  MessageSquare,
  Phone,
} from "lucide-react";
import Link from "next/link";
import { BriefcaseHand } from "@/components/illustrations/BriefcaseHand";
import { Button } from "@/components/ui/Button";
import { LOCATIONS } from "@/data/jobs";
import { CONTACT } from "@/lib/site";
import { Logo } from "./Logo";

const GROUPS = [
  {
    title: "Explore",
    links: [
      { href: "/jobs", label: "Job board" },
      { href: "/pricing", label: "Pricing" },
      { href: "/entrepreneurs", label: "Start a business" },
      { href: "/faq", label: "Questions and answers" },
      { href: "/#about", label: "About us" },
    ],
  },
  {
    title: "For candidates",
    links: [
      { href: "/join", label: "Create your profile" },
      { href: "/jobs?remote=1", label: "Remote roles" },
      { href: "/jobs?tool=quiz", label: "Work style quiz" },
      { href: "/jobs?tool=cv", label: "CV builder" },
      { href: "/certificates", label: "Get certificates" },
    ],
  },
  {
    title: "For corporations",
    links: [
      { href: "/hire", label: "Post an opening" },
      { href: "/#employers-form", label: "Request talent" },
      { href: "/#employers", label: "Our services" },
      { href: "/sponsors", label: "Sponsor or advertise" },
    ],
  },
  {
    title: "Browse by location",
    links: LOCATIONS.map((loc) => ({
      href: `/jobs?location=${encodeURIComponent(loc)}`,
      label: loc,
    })),
  },
  {
    title: "Terms and policies",
    links: [
      { href: "/privacy", label: "Privacy" },
      { href: "/terms", label: "Terms" },
    ],
  },
];

const ACCOUNT_LINKS = [
  { href: "/signin", label: "Sign in" },
  { href: "/join", label: "Create your profile" },
  { href: "/register", label: "Register your company" },
];

/**
 * Royal blue footer: the full logo on the left, link groups that fold open on
 * the right, then the motto, account links and the small print.
 */
export function Footer() {
  return (
    <footer className="space-y-3 px-3 pb-3 sm:space-y-4 sm:px-4 sm:pb-4">
      {/* Closing call to action, on its own light panel above the footer. */}
      <div className="relative isolate mx-auto w-full max-w-[1400px] overflow-hidden rounded-[1.125rem] bg-surface px-6 py-12 sm:rounded-[1rem] sm:px-10 sm:py-16 lg:px-14">
        <div
          aria-hidden
          className="dot-field inset-0 -z-10 [mask-image:radial-gradient(ellipse_55%_60%_at_100%_0%,#000_5%,transparent_70%)]"
        />
        <div className="flex flex-col gap-8 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <p className="inline-flex rounded-full border border-line-strong px-3 py-1 text-xs font-medium">
              Your next move
            </p>
            <h2 className="mt-5 max-w-md font-display text-[clamp(2rem,4vw,3.25rem)] leading-[1.02] font-bold tracking-[-0.04em] text-balance">
              Ready for what comes next?
            </h2>
            <p className="mt-4 max-w-md text-base leading-relaxed text-ink-soft">
              Whether you are looking for work or looking for people, we are
              here to make the connection.
            </p>
            <div className="mt-7 flex flex-wrap gap-2.5">
              <Button href="/join">
                Create your profile
                <ArrowUpRight aria-hidden className="size-4" />
              </Button>
              <Button href="/register" variant="outline">
                Post an opening
              </Button>
            </div>
          </div>
          <BriefcaseHand className="hidden w-52 shrink-0 sm:block lg:mr-8 lg:w-72" />
        </div>
      </div>

      <div className="mx-auto w-full max-w-[1400px] rounded-[1.125rem] bg-ink px-6 pt-14 pb-8 text-paper sm:rounded-[1rem] sm:px-10 sm:pt-20 lg:px-14">
        <div className="grid grid-cols-1 gap-12 lg:grid-cols-[minmax(0,0.8fr)_minmax(0,1.2fr)] lg:gap-20">
          <div>
            <Logo tone="paper" />
            <FooterContact />
          </div>

          <nav aria-label="Footer" className="border-t border-paper/20">
            {GROUPS.map((group) => (
              <details
                key={group.title}
                className="group border-b border-paper/20"
              >
                <summary className="flex cursor-pointer list-none items-center justify-between gap-4 py-5 text-lg text-paper/80 transition-colors hover:text-paper [&::-webkit-details-marker]:hidden">
                  {group.title}
                  <ChevronDown
                    aria-hidden
                    className="size-5 shrink-0 transition-transform duration-300 group-open:rotate-180"
                  />
                </summary>
                <ul className="grid gap-x-8 gap-y-3 pb-6 sm:grid-cols-2">
                  {group.links.map((link) => (
                    <li key={link.label}>
                      <Link
                        href={link.href}
                        className="text-base text-paper/75 decoration-1 underline-offset-4 transition-colors hover:text-paper hover:underline"
                      >
                        {link.label}
                      </Link>
                    </li>
                  ))}
                </ul>
              </details>
            ))}
          </nav>
        </div>

        <div className="mt-16 grid grid-cols-1 gap-10 sm:mt-24 lg:grid-cols-[minmax(0,0.8fr)_minmax(0,1.2fr)] lg:gap-20">
          <div className="order-last flex flex-col justify-end gap-2 text-sm text-paper/60 lg:order-first">
            <p>&copy; 2026 Job Rotator</p>
            <p>Designed and developed by Kimani McLeish</p>
            <a
              href="#main"
              className="mt-2 inline-flex items-center gap-1.5 self-start font-medium text-paper decoration-1 underline-offset-4 hover:underline"
            >
              Back to top
              <ArrowUp aria-hidden className="size-3.5" />
            </a>
          </div>
          <div className="grid grid-cols-1 gap-10 sm:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
            <div>
              <h2 className="text-base font-medium text-paper">
                Everyone should get a turn.
              </h2>
              <p className="mt-2 max-w-md text-base text-paper/70">
                Sub in, sub out. Where everyone gets a turn.
              </p>
            </div>
            <div>
              <h2 className="text-base font-medium text-paper">Your account</h2>
              <ul className="mt-2 space-y-2">
                {ACCOUNT_LINKS.map((link) => (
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
            </div>
          </div>
        </div>
      </div>
    </footer>
  );
}

/** Contact details from src/lib/site.ts. Empty values are not shown; the message link always is. */
function FooterContact() {
  const socials = Object.entries(CONTACT.social).filter(([, url]) => url);
  const label: Record<string, string> = {
    instagram: "Instagram",
    linkedin: "LinkedIn",
    facebook: "Facebook",
  };
  return (
    <ul className="mt-10 flex flex-col gap-2.5 text-sm text-paper/75">
      {CONTACT.email && (
        <li>
          <a
            href={`mailto:${CONTACT.email}`}
            className="inline-flex items-center gap-2 hover:text-paper hover:underline underline-offset-4"
          >
            <Mail aria-hidden className="size-4 text-accent" />
            {CONTACT.email}
          </a>
        </li>
      )}
      {CONTACT.phone && (
        <li>
          <a
            href={`tel:${CONTACT.phone.replace(/[^+\d]/g, "")}`}
            className="inline-flex items-center gap-2 hover:text-paper hover:underline underline-offset-4"
          >
            <Phone aria-hidden className="size-4 text-accent" />
            {CONTACT.phone}
          </a>
        </li>
      )}
      {CONTACT.city && (
        <li className="inline-flex items-center gap-2">
          <MapPin aria-hidden className="size-4 text-accent" />
          {CONTACT.city}
        </li>
      )}
      <li>
        <Link
          href="/#contact"
          className="inline-flex items-center gap-2 hover:text-paper hover:underline underline-offset-4"
        >
          <MessageSquare aria-hidden className="size-4 text-accent" />
          Send us a message
        </Link>
      </li>
      {socials.length > 0 && (
        <li className="flex flex-wrap gap-x-4 gap-y-1 pt-1">
          {socials.map(([key, url]) => (
            <a
              key={key}
              href={url}
              target="_blank"
              rel="noreferrer"
              className="font-medium text-paper hover:underline underline-offset-4"
            >
              {label[key]}
            </a>
          ))}
        </li>
      )}
    </ul>
  );
}
