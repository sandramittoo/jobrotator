import { ClerkProvider } from "@clerk/nextjs";
import type { Metadata, Viewport } from "next";
import { Figtree, Newsreader } from "next/font/google";
import { Suspense } from "react";
import { AnnouncementBar } from "@/components/layout/AnnouncementBar";
import { Footer } from "@/components/layout/Footer";
import { Header } from "@/components/layout/Header";
import { StructuredData } from "@/components/layout/StructuredData";
import { clerkTheme } from "@/components/auth/ClerkTheme";
import { ProfileReminder } from "@/components/auth/ProfileReminder";
import { Toaster } from "@/components/ui/Toaster";
import { CheckoutNotice } from "@/components/payments/CheckoutNotice";
import { clerkEnabled, clerkPublishableKey } from "@/lib/authMode";
import { INDEXABLE, SITE_URL } from "@/lib/site";
import "./globals.css";

// Figtree: a warm, open sans for headings, text and buttons; easy to read at
// every size. Newsreader: an editorial serif used sparingly for accents.
const figtree = Figtree({
  variable: "--font-figtree",
  subsets: ["latin"],
  display: "swap",
});

const newsreader = Newsreader({
  variable: "--font-newsreader",
  subsets: ["latin"],
  style: ["normal", "italic"],
  display: "swap",
});


export const metadata: Metadata = {
  metadataBase: new URL(SITE_URL),
  title: {
    default: "Job Rotator | Connecting Talent with Opportunity",
    template: "%s | Job Rotator",
  },
  description:
    "Job Rotator connects people with work that fits and helps employers find, screen and place the talent they need.",
  openGraph: {
    type: "website",
    siteName: "Job Rotator",
    locale: "en_CA",
  },
  twitter: { card: "summary_large_image" },
  applicationName: "Job Rotator",
  // Copies of the site (the demo, previews) stay out of search results.
  robots: INDEXABLE ? undefined : { index: false, follow: false },
  // The code Google Search Console gives when Job Rotator verifies the site.
  verification: process.env.GOOGLE_SITE_VERIFICATION ? { google: process.env.GOOGLE_SITE_VERIFICATION } : undefined,
};

export const viewport: Viewport = {
  themeColor: "#1b3a9a",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html
      lang="en-CA"
      data-scroll-behavior="smooth"
      className={`${figtree.variable} ${newsreader.variable}`}
    >
      <body className="flex min-h-dvh flex-col">
        {/* Clerk only when it is switched on; demo mode renders the page as before. */}
        {clerkEnabled ? (
          <ClerkProvider
            publishableKey={clerkPublishableKey}
            signInUrl="/signin"
            signUpUrl="/signup"
            // Clerk's own default is the home page, which never asks for a profile.
            signInFallbackRedirectUrl="/signin"
            signUpFallbackRedirectUrl="/signin"
            appearance={clerkTheme}
          >
            <Page>{children}</Page>
          </ClerkProvider>
        ) : (
          <Page>{children}</Page>
        )}
      </body>
    </html>
  );
}

function Page({ children }: { children: React.ReactNode }) {
  return (
    <>
      <StructuredData />
      <AnnouncementBar />
      <Header />
      <ProfileReminder />
      <main
        id="main"
        tabIndex={-1}
        className="flex-1 pb-16 outline-none sm:pb-24"
      >
        {children}
      </main>
      <Footer />
      {/* Stripe sends people back to the page they paid from. */}
      <Suspense fallback={null}>
        <CheckoutNotice />
      </Suspense>
      <Toaster />
    </>
  );
}
