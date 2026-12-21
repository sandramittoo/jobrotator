import type { NextConfig } from "next";

/**
 * Sent with every page. The CSP covers what cannot break loading: no framing
 * (clickjacking), no <base> hijack, no plugins. A script-src policy would need
 * a nonce per request, which turns off static prerendering, plus allowances
 * for Clerk; that is a separate change to test against the live sign-in.
 */
const SECURITY_HEADERS = [
  { key: "Content-Security-Policy", value: "frame-ancestors 'none'; base-uri 'self'; object-src 'none'" },
  { key: "X-Frame-Options", value: "DENY" },
  { key: "X-Content-Type-Options", value: "nosniff" },
  { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
  { key: "Permissions-Policy", value: "camera=(), microphone=(), geolocation=(), usb=()" },
];

const nextConfig: NextConfig = {
  cacheComponents: true,
  poweredByHeader: false,
  async headers() {
    return [{ source: "/:path*", headers: SECURITY_HEADERS }];
  },
  // jobrotator.com is the real address: the old vercel.app one sends people and search engines there.
  async redirects() {
    return [
      {
        source: "/:path*",
        has: [{ type: "host", value: "jobrotator.vercel.app" }],
        destination: "https://www.jobrotator.com/:path*",
        permanent: true,
      },
    ];
  },
  partialPrefetching: true,
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
