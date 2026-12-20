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
  ["grantAdmin", () => actions.grantAdmin("sandra@example.test", { getToken }), "POST", "/v1/admin/admins", { email: "sandra@example.test" }],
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

it.each([
  ["addCredential", () => actions.addCredential({ kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2024", expires: null }, { getToken }), "POST", "/v1/me/credentials", { kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2024", expires: null }],
  ["editCredential", () => actions.editCredential("c1", { kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2025", expires: null }, { getToken }), "PATCH", "/v1/me/credentials/c1", { kind: "certificate", name: "WHMIS", issuer: "Ontario", year: "2025", expires: null }],
  ["offerBuyout", () => actions.offerBuyout({ memberId: "m1", openingId: null, role: "Cook", amount: 150000, message: "" }, { getToken }), "POST", "/v1/me/buyouts", { memberId: "m1", openingId: null, role: "Cook", amount: 150000, message: "" }],
])("%s calls the API route", async (_n, run, method, url, body) => {
  await run();
  expect(lastCall()).toEqual({ url, method, body: JSON.stringify(body) });
});

it("deleteCredential sends a DELETE with no body", async () => {
  await actions.deleteCredential("c1", { getToken });
  expect(lastCall()).toEqual({ url: "/v1/me/credentials/c1", method: "DELETE", body: undefined });
});

it("uploadProof posts the file as multipart form data", async () => {
  const file = new File(["%PDF-1.4"], "proof.pdf", { type: "application/pdf" });
  await actions.uploadProof("c1", file, { getToken });
  const call = lastCall();
  expect(call.url).toBe("/v1/me/credentials/c1/proof");
  expect(call.method).toBe("POST");
  expect(call.body).toBeInstanceOf(FormData);
  expect((call.body as FormData).get("file")).toBeInstanceOf(File);
});

it("proofUrl reads the signed link for a credential's proof", async () => {
  fetchMock.mockResolvedValueOnce(new Response(JSON.stringify({ ok: true, url: "https://files.test/p?sig=1" }), { status: 200 }));
  await expect(actions.proofUrl("c1", { getToken })).resolves.toBe("https://files.test/p?sig=1");
  const [url, init] = fetchMock.mock.calls.at(-1) as unknown as [string, RequestInit];
  expect(url).toBe("https://api.test/v1/admin/credentials/c1/proof");
  expect(init.method ?? "GET").toBe("GET");
});
