import { afterEach, beforeEach, describe, expect, test } from "vitest";
import { lookUpRole, RoleLookupError } from "../../src/lib/authApi";

const API = "https://api.test";
const token = async () => "tok";
const realFetch = globalThis.fetch;

/** Answers each path with a status; records the calls. */
function mockApi(answers: Record<string, number | "network">) {
  const calls: { url: string; auth: string | null }[] = [];
  globalThis.fetch = (async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    calls.push({ url, auth: new Headers(init?.headers).get("Authorization") });
    const answer = answers[url.replace(API, "")];
    if (answer === "network" || answer === undefined) throw new TypeError("Failed to fetch");
    const ok = answer >= 200 && answer < 300;
    return new Response(JSON.stringify(ok ? { ok: true } : { ok: false, message: `status ${answer}` }), {
      status: answer,
      headers: { "Content-Type": "application/json" },
    });
  }) as typeof fetch;
  return calls;
}

beforeEach(() => {
  process.env.NEXT_PUBLIC_API_URL = API;
});
afterEach(() => {
  globalThis.fetch = realFetch;
});

test("a member profile answers member, with the bearer token", async () => {
  const calls = mockApi({ "/v1/me/member": 200 });
  expect(await lookUpRole(token)).toBe("member");
  expect(calls).toEqual([{ url: `${API}/v1/me/member`, auth: "Bearer tok" }]);
});

test("an employer profile answers employer", async () => {
  mockApi({ "/v1/me/member": 403, "/v1/me/employer": 200 });
  expect(await lookUpRole(token)).toBe("employer");
});

for (const [member, employer] of [
  [403, 403],
  [404, 404],
  [403, 404],
] as const) {
  test(`no profile only when both probes say not this role (${member}, ${employer})`, async () => {
    mockApi({ "/v1/me/member": member, "/v1/me/employer": employer });
    expect(await lookUpRole(token)).toBeNull();
  });
}

for (const [label, answers] of [
  ["member probe 500", { "/v1/me/member": 500 }],
  ["member probe 401", { "/v1/me/member": 401 }],
  ["employer probe 502", { "/v1/me/member": 403, "/v1/me/employer": 502 }],
  ["network or CORS failure", { "/v1/me/member": "network" }],
] as const) {
  test(`throws instead of "no profile" on ${label}`, async () => {
    mockApi(answers as Record<string, number | "network">);
    await expect(lookUpRole(token)).rejects.toBeInstanceOf(RoleLookupError);
  });
}

test("throws when NEXT_PUBLIC_API_URL is not set, without calling anything", async () => {
  delete process.env.NEXT_PUBLIC_API_URL;
  const calls = mockApi({ "/v1/me/member": 403, "/v1/me/employer": 403 });
  await expect(lookUpRole(token)).rejects.toBeInstanceOf(RoleLookupError);
  expect(calls).toHaveLength(0);
});

test("throws when there is no session token", async () => {
  mockApi({ "/v1/me/member": 403, "/v1/me/employer": 403 });
  await expect(lookUpRole(async () => null)).rejects.toBeInstanceOf(RoleLookupError);
});
