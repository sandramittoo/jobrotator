import { ArrowUpRight } from "lucide-react";
import type { Metadata } from "next";
import Image from "next/image";
import Link from "next/link";
import { CertificateSeal } from "@/components/illustrations/Spots";
import { CERTIFICATES } from "@/data/certificates";
import { PageTransition } from "@/components/ui/PageTransition";
import { Container, Eyebrow } from "@/components/ui/SectionHeading";

export const metadata: Metadata = {
  title: "Certificates",
  description:
    "Where to get the certificates Ontario openings ask for: Food Handler, Smart Serve, Working at Heights, WHMIS, first aid and more.",
  alternates: { canonical: "/certificates" },
};

export default function CertificatesPage() {
  return (
    <PageTransition>
      <Container className="pt-10 pb-16 sm:pt-16">
        <div className="flex items-end justify-between gap-8">
          <div>
            <Eyebrow>Certificates</Eyebrow>
            <h1 className="mt-5 font-display text-[clamp(2.4rem,5.5vw,4rem)] leading-[0.98] font-bold tracking-[-0.035em] lg:whitespace-nowrap">
              Certificates that open doors.
            </h1>
            <p className="mt-5 max-w-2xl text-lg leading-relaxed text-ink-soft">
              Some openings ask for a certificate. Here is where people in Ontario
              get the common ones. Once you have one, add it to{" "}
              <Link
                href="/account"
                className="font-medium text-ink underline underline-offset-4"
              >
                your profile
              </Link>{" "}
              with proof, and every opening that asks for it can reach you.
            </p>
          </div>
          <CertificateSeal className="hidden w-60 shrink-0 xl:block" />
        </div>

        <ul className="mt-12 grid gap-4 md:grid-cols-2 lg:grid-cols-3">
          {CERTIFICATES.map((c) => (
            <li key={c.name} className="card flex flex-col overflow-hidden">
              <Image
                src={c.photo}
                alt={c.alt}
                placeholder="blur"
                sizes="(min-width: 1024px) 33vw, (min-width: 768px) 50vw, 100vw"
                className="aspect-[3/2] w-full object-cover"
              />
              <div className="flex flex-1 flex-col p-6">
                <p className="text-sm font-medium text-ink-soft">{c.forWork}</p>
                <h2 className="mt-2 font-display text-xl font-bold tracking-[-0.02em]">
                  {c.name}
                </h2>
                <p className="mt-3 flex-1 leading-relaxed text-ink-soft">
                  {c.about}
                </p>
                <ul className="mt-5 flex flex-col gap-2">
                  {c.links.map((l) => (
                    <li key={l.href}>
                      <a
                        href={l.href}
                        target="_blank"
                        rel="noopener noreferrer"
                        className="inline-flex items-center gap-1.5 font-medium text-ink underline-offset-4 hover:underline"
                      >
                        {l.label}
                        <ArrowUpRight aria-hidden className="size-4" />
                        <span className="sr-only">(opens in a new tab)</span>
                      </a>
                    </li>
                  ))}
                </ul>
              </div>
            </li>
          ))}
        </ul>

        <p className="mt-10 max-w-2xl text-sm leading-relaxed text-ink-soft">
          Costs, course times and rules are set by each program and can change,
          so check its page before you sign up.
        </p>
      </Container>
    </PageTransition>
  );
}
