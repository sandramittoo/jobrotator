import { describe, expect, it } from "vitest";
import { PRIMARY_URL, siteFor } from "./site";

describe("siteFor", () => {
  it("names jobrotator.com on the main Vercel project, whatever Vercel calls it", () => {
    expect(siteFor({ VERCEL_PROJECT_PRODUCTION_URL: "jobrotator.vercel.app" })).toEqual({ url: PRIMARY_URL, indexable: true });
    expect(siteFor({ VERCEL_PROJECT_PRODUCTION_URL: "www.jobrotator.com" })).toEqual({ url: PRIMARY_URL, indexable: true });
  });

  it("keeps the demo site on its own address and out of Google", () => {
    expect(siteFor({ VERCEL_PROJECT_PRODUCTION_URL: "jobrotator-demo.vercel.app" })).toEqual({
      url: "https://jobrotator-demo.vercel.app",
      indexable: false,
    });
  });

  it("is localhost and not indexed on a developer machine", () => {
    expect(siteFor({})).toEqual({ url: "http://localhost:3000", indexable: false });
  });
});
