import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { ApiFailure } from "@/lib/apiClient";
import * as actions from "./remoteActions";

const getToken = async () => "tok";
let fetchMock: ReturnType<typeof vi.fn>;

beforeEach(() => {
  process.env.NEXT_PUBLIC_API_URL = "https://api.test";
  fetchMock = vi.fn(async () => new Response(JSON.stringify({ ok: true }), { status: 200 }));
  vi.stubGlobal("fetch", fetchMock);
});
afterEach(() => vi.unstubAllGlobals());

function lastCall() {
  const [url, init] = fetchMock.mock.calls.at(-1) as unknown as [string, RequestInit];
  return { url: url.replace("https://api.test", ""), method: init.method, body: init.body };
}

it.each([
  ["respondToOffer", () => actions.respondToOffer("o1", true, { getToken }), "POST", "/v1/me/offers/o1", { accept: true }],
  ["updateMember", () => actions.updateMember({ phone: "416-555-0100" } as never, { getToken }), "PATCH", "/v1/me/member", { phone: "416-555-0100" }],
  ["setMemberStatus", () => actions.setMemberStatus("paused", { getToken }), "POST", "/v1/me/member/status", { status: "paused" }],
  ["setOpeningStatus", () => actions.setOpeningStatus("o1", "closed", { getToken }), "PATCH", "/v1/me/openings/o1/status", { status: "closed" }],
  ["respondToBuyout", () => actions.respondToBuyout("b1", false, { getToken }), "POST", "/v1/me/buyouts/b1", { accept: false }],
  ["verifyCredential", () => actions.verifyCredential("c1", true, { getToken }), "POST", "/v1/admin/credentials/c1/verify", { verified: true }],
])("%s calls the API route", async (_n, run, method, url, body) => {
  await run();
  expect(lastCall()).toEqual({ url, method, body: JSON.stringify(body) });
});

it("markBuyoutPaid posts with no body", async () => {
  await actions.markBuyoutPaid("b1", { getToken });
  expect(lastCall()).toEqual({ url: "/v1/admin/buyouts/b1/paid", method: "POST", body: undefined });
});

it("a refused action throws ApiFailure and does not hide the message", async () => {
  fetchMock.mockResolvedValueOnce(new Response(JSON.stringify({ ok: false, message: "This offer has ended." }), { status: 409 }));
  await expect(actions.respondToOffer("o1", true, { getToken })).rejects.toMatchObject({
    constructor: ApiFailure,
    status: 409,
    message: "This offer has ended.",
  });
});
