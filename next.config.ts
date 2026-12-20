import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  /* config options here */
  cacheComponents: true,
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
