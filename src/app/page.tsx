import type { Metadata } from "next";
import { About } from "@/components/home/About";
import { Contact } from "@/components/home/Contact";
import { EveryoneWelcome } from "@/components/home/EveryoneWelcome";
import { FeaturedRoles } from "@/components/home/FeaturedRoles";
import { ForEmployers } from "@/components/home/ForEmployers";
import { Hero } from "@/components/home/Hero";
import { HowItWorks } from "@/components/home/HowItWorks";
import { PartnerStrip } from "@/components/partners/PartnerStrip";
import { PageTransition } from "@/components/ui/PageTransition";

export const metadata: Metadata = {
  title: { absolute: "Job Rotator | Connecting Talent with Opportunity" },
  description:
    "Find work that fits your life, or find the people who will move your business forward. Recruitment, screening, placement and workforce rotation.",
  alternates: { canonical: "/" },
  openGraph: {
    title: "Job Rotator | Connecting Talent with Opportunity",
    description:
      "Find work that fits your life, or find the people who will move your business forward.",
    url: "/",
  },
};

export default function HomePage() {
  return (
    <PageTransition>
      <>
        <Hero />
        <PartnerStrip />
        <HowItWorks />
        <FeaturedRoles />
        <EveryoneWelcome />
        <ForEmployers />
        <About />
        <Contact />
      </>
    </PageTransition>
  );
}
