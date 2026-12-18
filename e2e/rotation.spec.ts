import { expect, test, type Page } from "@playwright/test";
import {
  E2E_CITY,
  E2E_FIELD,
  EMPLOYER_EMAIL,
  ensureAvailableMember,
  ensureEmployer,
  MEMBER_FIRST_NAME,
  runCredential,
  signIn,
} from "./staging";

/**
 * The rotation end to end, on the staging API with two Clerk test users:
 * an employer posts same-day cover, the member it is offered to says yes,
 * and the employer's line shows that yes.
 *
 * The opening requires a certificate that only this run's member holds, so
 * staging's seeded sample members never take the offer first.
 */
const demo = process.env.E2E_DEMO === "1";

/** The site's selects are listbox comboboxes: open one and pick an option. */
async function choose(page: Page, label: string, option: string) {
  await page.getByRole("combobox", { name: label }).click();
  await page.getByRole("option", { name: option, exact: true }).click();
}

test.describe("rotation on the real API", () => {
  test.skip(demo, "Needs Clerk and the staging API");
  test.describe.configure({ timeout: 180_000 });

  const runId = Date.now().toString();
  const title = `E2E cover ${runId}`;
  const credential = runCredential(runId);
  let memberEmail = "";

  test.beforeAll(async ({ browser }) => {
    test.setTimeout(180_000);
    await ensureEmployer(browser);
    memberEmail = await ensureAvailableMember(browser, credential);
  });

  test("employer posts cover, member accepts, employer sees the yes", async ({ browser }) => {
    // 1. The employer posts same-day cover.
    const employerContext = await browser.newContext();
    const employer = await employerContext.newPage();
    await signIn(employer, EMPLOYER_EMAIL);
    await employer.goto("/hire");
    await expect(employer.getByRole("heading", { name: "E2E Rotation Test Co" })).toBeVisible();
    // The demo note is for the demo store only.
    await expect(employer.getByText("saved in this browser only")).toHaveCount(0);

    await employer.getByRole("button", { name: "Need cover today" }).first().click();
    await employer.getByLabel("Job title").fill(title);
    await choose(employer, "Field", E2E_FIELD);
    await choose(employer, "Location", E2E_CITY);
    await employer.getByLabel(/^Pay per hour/).fill("24");
    await employer.getByLabel("About the work").fill("Cover the front desk today while our regular person is off sick.");
    await employer.locator("#custom-certificate").fill(credential);
    await employer.getByRole("button", { name: "Add", exact: true }).click();
    await employer.getByRole("button", { name: "Post and start the rotation" }).click();
    await expect(employer.getByText("Posted. It is live on the")).toBeVisible();
    await expect(employer.locator("article", { hasText: title })).toBeVisible();

    // 2. The member sees the offer and says yes.
    const memberContext = await browser.newContext();
    const member = await memberContext.newPage();
    await signIn(member, memberEmail);
    await member.goto("/account");
    const offer = member.locator("article", { hasText: title });
    await expect(offer).toBeVisible();
    await offer.getByRole("button", { name: "Yes, I will take it" }).click();
    await expect(member.getByText("You are on a placement")).toBeVisible();
    await expect(member.locator("article", { hasText: title })).toHaveCount(0);

    // 3. The employer's line shows the yes, by first name only.
    await employer.reload();
    const card = employer.locator("article", { hasText: title });
    await card.getByRole("button", { expanded: false }).click();
    const accepted = card.getByRole("listitem").filter({ hasText: "Said yes" });
    await expect(accepted).toBeVisible();
    await expect(accepted).toContainText(MEMBER_FIRST_NAME);
    await expect(accepted).not.toContainText(memberEmail);

    await memberContext.close();
    await employerContext.close();
  });
});
