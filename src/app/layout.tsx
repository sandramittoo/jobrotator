import type { Metadata, Viewport } from "next";
import { Figtree, Newsreader } from "next/font/google";
import { AnnouncementBar } from "@/components/layout/AnnouncementBar";
import { Footer } from "@/components/layout/Footer";
import { Header } from "@/components/layout/Header";
import { StructuredData } from "@/components/layout/StructuredData";
import { SITE_URL } from "@/lib/site";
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
        <StructuredData />
        
        <AnnouncementBar />
        <Header />
        <main
          id="main"
          tabIndex={-1}
          className="flex-1 pb-16 outline-none sm:pb-24"
        >
          {children}
        </main>
        <Footer />
      </body>
    </html>
  );
}
