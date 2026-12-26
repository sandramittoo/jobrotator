import type { Metadata } from "next";
import { Suspense } from "react";
import { CardPage } from "@/components/platform/MemberCard";
import { Skeleton } from "@/components/ui/Skeleton";
import { Container } from "@/components/ui/SectionHeading";

/**
 * What a member's QR code opens. Never indexed, and the address is not sent
 * on to other sites: the code in it is the only key to the card.
 */
export const metadata: Metadata = {
  title: "Member card",
  robots: { index: false, follow: false },
  referrer: "no-referrer",
};

// Every card is a different person, read when the page is asked for, and the shared header reads the path.
// Let this one page wait for its request instead of being prerendered.
export const instant = false;

export default function MemberCardPage({ params }: PageProps<"/card/[token]">) {
  return (
    <section className="bg-surface/60 py-12 sm:py-16">
      <Container>
        <Suspense fallback={<Skeleton className="mx-auto h-[30rem] w-full max-w-4xl rounded-[1.25rem]" />}>
          {params.then(({ token }) => (
            <CardPage token={token} />
          ))}
        </Suspense>
      </Container>
    </section>
  );
}
