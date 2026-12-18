import { expect, test } from "@playwright/test";

const demo = process.env.E2E_DEMO === "1";

test.describe("signed-out visitors", () => {
  test.skip(demo, "Clerk is off in demo mode");

  for (const path of ["/admin", "/account", "/hire"]) {
    test(`${path} redirects to /signin`, async ({ page }) => {
      await page.goto(path);
      await expect(page).toHaveURL(/\/signin(\?|$)/);
      expect(new URL(page.url()).searchParams.get("next")).toBe(path);
      await expect(page.getByRole("heading", { name: "Sign in", level: 1 })).toBeVisible();
    });
  }

  test("/signin shows Clerk's sign-in form under the site heading", async ({ page }) => {
    await page.goto("/signin");
    await expect(page.getByRole("heading", { name: "Sign in", level: 1 })).toBeVisible();
    await expect(page.getByLabel(/email address/i)).toBeVisible();
    // The demo sample accounts are not offered when Clerk is on.
    await expect(page.getByText("Trying the demo?")).toHaveCount(0);
  });

  test("/join and /register start with Clerk's sign up", async ({ page }) => {
    await page.goto("/join");
    await expect(page.getByRole("heading", { name: "Multiple talents. Multiple opportunities.", level: 1 })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Create your account" })).toBeVisible();
    await expect(page.getByLabel(/email address/i)).toBeVisible();

    await page.goto("/register");
    await expect(page.getByRole("heading", { name: "Register your company", level: 1 })).toBeVisible();
    await expect(page.getByLabel(/email address/i)).toBeVisible();
  });

  test("public pages stay open", async ({ page }) => {
    await page.goto("/jobs");
    await expect(page).toHaveURL(/\/jobs$/);
  });
});

test.describe("demo mode", () => {
  test.skip(!demo, "Only in demo mode");

  test("/admin shows the demo sign-in card, not a redirect", async ({ page }) => {
    await page.goto("/admin");
    await expect(page).toHaveURL(/\/admin$/);
    await expect(page.getByRole("heading", { name: "Admin sign in" })).toBeVisible();
  });

  test("the demo sign-in form still signs a sample member in", async ({ page }) => {
    await page.goto("/signin");
    await page.getByRole("button", { name: /Member/ }).click();
    await page.getByRole("button", { name: "Sign in", exact: true }).click();
    await expect(page).toHaveURL(/\/account/);
  });

  test("the demo join wizard still asks for a password", async ({ page }) => {
    await page.goto("/join");
    await expect(page.getByLabel("Create a password")).toBeVisible();
  });
});
