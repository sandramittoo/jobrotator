import { expect, test } from "@playwright/test";
import { jobs } from "../src/data/jobs";
import { API_URL } from "./staging";

/**
 * The public forms on the real API (staging). The sender uses a reserved
 * example.com address, so the API never mails them back; the team copy goes
 * to staging's CONTACT_INBOX.
 */
const demo = process.env.E2E_DEMO === "1";

test.describe("forms on the real API", () => {
  test.skip(demo, "Needs the staging API");

  test("the startup form is saved by the API and thanks the sender", async ({ page }) => {
    await page.goto("/entrepreneurs");
    const form = page.getByRole("form", { name: "Startup help request" });
    await form.getByLabel("Your name").fill("E2E Startup Tester");
    await form.getByLabel("Email").fill("e2e-startup@example.com");
    await form.getByLabel("Business name").fill("E2E Test Bakery");
    await form.getByLabel("Tell us about your business").fill("An automated check that the startup form reaches the API.");

    const sent = page.waitForResponse((r) => r.url().endsWith("/v1/forms/startup") && r.request().method() === "POST");
    await form.getByRole("button", { name: "Ask for startup help" }).click();
    expect((await sent).status()).toBe(200);

    await expect(page.getByText("Thank you. We will be in touch soon to talk about your business.")).toBeVisible();
  });

  test("a sample listing explains there is no one to apply to", async ({ page }) => {
    const sample = jobs[0];
    await page.goto(`/jobs?id=${sample.id}`);
    await page.getByRole("button", { name: /^Apply/ }).first().click();

    await expect(page.getByRole("heading", { name: "This is a sample listing" })).toBeVisible();
    await expect(page.getByRole("form", { name: `Apply for ${sample.title}` })).toHaveCount(0);
  });

  test("an application to a real opening is sent to the API with its CV", async ({ page, request }) => {
    const listed = (await (await request.get(`${API_URL}/v1/jobs`)).json()) as { jobs: { id: string; title: string }[] };
    test.skip(listed.jobs.length === 0, "Staging has no posted openings to apply to");
    const job = listed.jobs[0];

    await page.goto(`/jobs?id=${job.id}`);
    await page.getByRole("button", { name: /^Apply/ }).first().click();
    const form = page.getByRole("form", { name: `Apply for ${job.title}` });
    await form.getByLabel("Full name").fill("E2E Applicant");
    await form.getByLabel("Email").fill("e2e-applicant@example.com");
    await form.getByLabel("Phone").fill("416 555 0123");
    // The smallest file that sniffs as a PDF.
    await form.getByLabel("Resume").setInputFiles({ name: "cv.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4\n%%EOF\n") });
    await form.getByLabel(/I agree that Job Rotator may store my details/).check();

    const sent = page.waitForResponse((r) => r.url().endsWith("/v1/applications") && r.request().method() === "POST");
    await form.getByRole("button", { name: "Submit application" }).click();
    expect((await sent).status()).toBe(200);
    await expect(page.getByRole("heading", { name: "Application sent" })).toBeVisible();
  });
});
