import { SITE_URL } from "@/lib/site";

/**
 * Organization and WebSite schema for search engines. The site search action
 * lets Google offer a search box that lands on the job board.
 * Job listings are sample data, so they are deliberately not marked up as JobPosting.
 */
export function StructuredData() {
  const data = {
    "@context": "https://schema.org",
    "@graph": [
      {
        "@type": "Organization",
        "@id": `${SITE_URL}/#organization`,
        name: "Job Rotator",
        alternateName: "JobRotator",
        url: SITE_URL,
        logo: `${SITE_URL}/logo.png`,
        slogan: "Connecting Talent with Opportunity",
        employee: { "@type": "Person", name: "Sandra Mittoo", jobTitle: "Chief Executive Officer" },
      },
      {
        "@type": "WebSite",
        "@id": `${SITE_URL}/#website`,
        url: SITE_URL,
        name: "Job Rotator",
        alternateName: "JobRotator",
        publisher: { "@id": `${SITE_URL}/#organization` },
        potentialAction: {
          "@type": "SearchAction",
          target: { "@type": "EntryPoint", urlTemplate: `${SITE_URL}/jobs?q={search_term_string}` },
          "query-input": "required name=search_term_string",
        },
      },
    ],
  };
  return (
    <script
      type="application/ld+json"
      // JSON.stringify output with "<" escaped cannot break out of the script tag.
      dangerouslySetInnerHTML={{ __html: JSON.stringify(data).replace(/</g, "\\u003c") }}
    />
  );
}
