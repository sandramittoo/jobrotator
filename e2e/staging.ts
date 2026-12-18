import { clerk } from "@clerk/testing/playwright";
import { loadEnvConfig } from "@next/env";
import type { Browser, Page } from "@playwright/test";

/**
 * Test people for the rotation e2e, on the Clerk dev instance and the
 * staging API. Everything here is idempotent: a user or profile that
 * already exists is reused, never wiped. Staging's seeded sample data is
 * never touched; the suite only adds its own records.
 */

// The workers need the dev instance keys and the API url from .env.local. Values are never printed.
loadEnvConfig(process.cwd());

const BAPI = "https://api.clerk.com/v1";

export const API_URL = (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/+$/, "");

/** Clerk dev instances treat +clerk_test addresses as test emails (code 424242, no real mail sent). */
export const EMPLOYER_EMAIL = "e2e-employer+clerk_test@example.com";
const memberEmail = (n: number) => (n === 1 ? "e2e-member+clerk_test@example.com" : `e2e-member-${n}+clerk_test@example.com`);

export const MEMBER_FIRST_NAME = "Ezra";
export const E2E_CITY = "Toronto";
export const E2E_FIELD = "Customer Service";
/** Every e2e credential starts with this, so old ones can be found and removed. */
const CREDENTIAL_PREFIX = "E2E rotation token";

async function bapi<T>(method: string, path: string, body?: unknown): Promise<T> {
  const secret = process.env.CLERK_SECRET_KEY;
  if (!secret) throw new Error("CLERK_SECRET_KEY is not set (see .env.local).");
  const res = await fetch(`${BAPI}${path}`, {
    method,
    headers: { Authorization: `Bearer ${secret}`, "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!res.ok) throw new Error(`Clerk ${method} ${path} answered ${res.status}: ${(await res.text()).slice(0, 300)}`);
  return (await res.json()) as T;
}

/** Finds the Clerk user with this email, or creates it. */
async function ensureClerkUser(email: string, firstName: string, lastName: string) {
  const found = await bapi<{ id: string }[]>("GET", `/users?email_address=${encodeURIComponent(email)}`);
  if (found[0]) return found[0].id;
  const created = await bapi<{ id: string }>("POST", "/users", {
    email_address: [email],
    first_name: firstName,
    last_name: lastName,
    // Sign-in uses a ticket, so nobody ever types this.
    password: `e2e-${crypto.randomUUID()}`,
    skip_password_checks: true,
  });
  return created.id;
}

type ApiAnswer = { status: number; body: Record<string, unknown> | null };

/** Calls the API from the signed-in page, with the page's own Clerk session token (so its origin is the site's). */
export async function api(page: Page, method: string, path: string, body?: unknown): Promise<ApiAnswer> {
  return page.evaluate(
    async ({ base, method, path, body }) => {
      const token = await window.Clerk.session?.getToken();
      const res = await fetch(`${base}${path}`, {
        method,
        headers: { Authorization: `Bearer ${token}`, ...(body === undefined ? {} : { "Content-Type": "application/json" }) },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      return { status: res.status, body: (await res.json().catch(() => null)) as Record<string, unknown> | null };
    },
    { base: API_URL, method, path, body },
  );
}

function expectOk(res: ApiAnswer, what: string) {
  if (res.status >= 300) throw new Error(`${what} failed with ${res.status}: ${JSON.stringify(res.body).slice(0, 300)}`);
}

/** Opens the site and signs in as this email (a ticket sign-in through Clerk's testing helpers). */
export async function signIn(page: Page, email: string) {
  await page.goto("/");
  await clerk.signIn({ page, emailAddress: email });
}

/** The employer test user and their company profile on staging. */
export async function ensureEmployer(browser: Browser) {
  await ensureClerkUser(EMPLOYER_EMAIL, "Rory", "Employer");
  const context = await browser.newContext();
  const page = await context.newPage();
  try {
    await signIn(page, EMPLOYER_EMAIL);
    const me = await api(page, "GET", "/v1/me/employer");
    if (me.status !== 200) {
      expectOk(
        await api(page, "POST", "/v1/employers", {
          name: "E2E Rotation Test Co",
          contact: "Rory Employer",
          email: EMPLOYER_EMAIL,
          location: E2E_CITY,
        }),
        "Registering the e2e employer",
      );
    }
  } finally {
    await context.close();
  }
}

const MEMBER_PROFILE = {
  location: E2E_CITY,
  anyLocation: false,
  skills: [{ field: E2E_FIELD, title: "Front desk", years: 3 }],
  kinds: ["cover", "temporary"],
  hours: "either",
  // In the past, so the member can take work that starts today.
  availableFrom: "2026-01-01",
  groups: [],
  plan: "standard",
};

/**
 * A member test user who is available for offers. A member who said yes in
 * an earlier run stays placed until that placement ends, so the next run
 * uses the next numbered test member instead of failing. The member then
 * holds this run's own certificate, so only they qualify for the opening.
 */
export async function ensureAvailableMember(browser: Browser, credential: string) {
  for (let n = 1; n <= 20; n++) {
    const email = memberEmail(n);
    await ensureClerkUser(email, MEMBER_FIRST_NAME, `Member${n}`);
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
      await signIn(page, email);
      let me = await api(page, "GET", "/v1/me/member");
      if (me.status !== 200) {
        expectOk(
          await api(page, "POST", "/v1/members", {
            ...MEMBER_PROFILE,
            name: `${MEMBER_FIRST_NAME} Member${n}`,
            email,
            phone: "416-555-0100",
            headline: "E2E test member",
            about: "",
            referredBy: "",
          }),
          "Joining as the e2e member",
        );
        me = await api(page, "GET", "/v1/me/member");
      }
      const member = (me.body?.member ?? {}) as { status?: string; credentials?: { id: string; name: string }[] };
      if (member.status !== "available") continue;

      expectOk(await api(page, "PATCH", "/v1/me/member", MEMBER_PROFILE), "Updating the e2e member");
      for (const c of member.credentials ?? [])
        if (c.name.startsWith(CREDENTIAL_PREFIX)) await api(page, "DELETE", `/v1/me/credentials/${c.id}`);
      expectOk(
        await api(page, "POST", "/v1/me/credentials", { kind: "certificate", name: credential, issuer: "Job Rotator e2e", year: "2026", expires: null }),
        "Adding the e2e certificate",
      );
      return email;
    } finally {
      await context.close();
    }
  }
  throw new Error("No e2e member is available: every numbered test member is still placed.");
}

export function runCredential(runId: string) {
  return `${CREDENTIAL_PREFIX} ${runId}`;
}
