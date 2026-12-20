/** The one address Google should know Job Rotator by. */
export const PRIMARY_URL = "https://www.jobrotator.com";

/**
 * Which address this build calls home, and whether search engines may index
 * it. The main Vercel project always names jobrotator.com, even while Vercel
 * still reports its vercel.app address, so Google never ranks a copy. Any
 * other deployment (the demo site, a preview) keeps its own address and is
 * kept out of search results.
 */
export function siteFor(env: { VERCEL_PROJECT_PRODUCTION_URL?: string }): { url: string; indexable: boolean } {
  const host = env.VERCEL_PROJECT_PRODUCTION_URL;
  if (!host) return { url: "http://localhost:3000", indexable: false };
  if (host === "jobrotator.vercel.app" || host === "jobrotator.com" || host === "www.jobrotator.com") {
    return { url: PRIMARY_URL, indexable: true };
  }
  return { url: `https://${host}`, indexable: false };
}

const site = siteFor({ VERCEL_PROJECT_PRODUCTION_URL: process.env.VERCEL_PROJECT_PRODUCTION_URL });
export const SITE_URL = site.url;
export const INDEXABLE = site.indexable;

/**
 * Public contact details shown in the footer and on the legal pages.
 * Fill these in with Job Rotator's real details; anything left empty is
 * simply not shown.
 */
export const CONTACT = {
  email: "",
  phone: "",
  /** City and province, for example "Toronto, Ontario". */
  city: "",
  social: {
    instagram: "",
    linkedin: "",
    facebook: "",
  },
};

/** The date the Privacy Policy and Terms were last updated. */
export const LEGAL_UPDATED = "2026-12-17";
