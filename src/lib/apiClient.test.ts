import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiFailure, apiFetch, apiFile } from "./apiClient";

const API = "https://api.test";
const token = async () => "tok";

function reply(status: number, body: unknown) {
  return vi.fn(async () => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } }));
}

beforeEach(() => {
  process.env.NEXT_PUBLIC_API_URL = API;
});
afterEach(() => {
  vi.unstubAllGlobals();
});

describe("apiFetch", () => {
  it("throws ApiFailure with status and field errors on ok:false", async () => {
    vi.stubGlobal("fetch", reply(422, { ok: false, message: "x", errors: { phone: "bad" } }));
    const err = await apiFetch("/v1/members", { method: "POST", json: {}, getToken: token }).catch((e) => e);
    expect(err).toBeInstanceOf(ApiFailure);
    expect(err.status).toBe(422);
    expect(err.message).toBe("x");
    expect(err.errors.phone).toBe("bad");
  });

  it("sends the bearer token and a JSON body, and returns the parsed envelope", async () => {
    const fetchMock = reply(200, { ok: true, member: { id: "m1" } });
    vi.stubGlobal("fetch", fetchMock);
    const res = await apiFetch<{ member: { id: string } }>("/v1/me/member", { method: "PATCH", json: { name: "A" }, getToken: token });
    expect(res.member.id).toBe("m1");
    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe(`${API}/v1/me/member`);
    const headers = new Headers(init.headers);
    expect(headers.get("Authorization")).toBe("Bearer tok");
    expect(headers.get("Content-Type")).toBe("application/json");
    expect(init.body).toBe(JSON.stringify({ name: "A" }));
  });

  it("treats ok:false on a 200 as a failure", async () => {
    vi.stubGlobal("fetch", reply(200, { ok: false, message: "nope" }));
    await expect(apiFetch("/v1/jobs", { getToken: token })).rejects.toMatchObject({ status: 200, message: "nope" });
  });

  it("fails with status 0 and no request when the API url is unset", async () => {
    delete process.env.NEXT_PUBLIC_API_URL;
    const fetchMock = reply(200, { ok: true });
    vi.stubGlobal("fetch", fetchMock);
    await expect(apiFetch("/v1/jobs", { getToken: token })).rejects.toMatchObject({ status: 0 });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("fails with 401 when there is no token, and sends nothing", async () => {
    const fetchMock = reply(200, { ok: true });
    vi.stubGlobal("fetch", fetchMock);
    await expect(apiFetch("/v1/me/member", { getToken: async () => null })).rejects.toMatchObject({ status: 401 });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("fails with status 0 on a network error", async () => {
    vi.stubGlobal("fetch", vi.fn(async () => { throw new TypeError("Failed to fetch"); }));
    await expect(apiFetch("/v1/jobs", { getToken: token })).rejects.toMatchObject({ status: 0 });
  });

  it("gives a plain message when the body is not JSON", async () => {
    vi.stubGlobal("fetch", vi.fn(async () => new Response("<html>", { status: 502 })));
    await expect(apiFetch("/v1/jobs", { getToken: token })).rejects.toMatchObject({ status: 502 });
  });

  it("can skip the token for public routes", async () => {
    const fetchMock = reply(200, { ok: true, jobs: [] });
    vi.stubGlobal("fetch", fetchMock);
    await apiFetch("/v1/jobs", { auth: false });
    const [, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(new Headers(init.headers).get("Authorization")).toBeNull();
  });
});

describe("apiFile", () => {
  it("returns the file with its type, asked for with the token", async () => {
    const fetchMock = vi.fn(async () => new Response("%PDF-1.4", { status: 200, headers: { "Content-Type": "application/pdf" } }));
    vi.stubGlobal("fetch", fetchMock);
    const file = await apiFile("/v1/me/member/resume", { getToken: token });
    expect(file.type).toBe("application/pdf");
    expect(await file.text()).toBe("%PDF-1.4");
    const [, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer tok");
  });

  it("gives the API's own message when it refuses", async () => {
    vi.stubGlobal("fetch", reply(404, { ok: false, message: "Not found." }));
    await expect(apiFile("/v1/me/member/resume", { getToken: token })).rejects.toMatchObject({ status: 404, message: "Not found." });
  });

  it("never treats a JSON answer as the file", async () => {
    vi.stubGlobal("fetch", reply(200, { ok: true, url: "https://files.test/x" }));
    await expect(apiFile("/v1/me/member/resume", { getToken: token })).rejects.toBeInstanceOf(ApiFailure);
  });
});

describe("apiFetch with a form", () => {
  it("sends FormData as is, with no JSON content type", async () => {
    const fetchMock = reply(200, { ok: true });
    vi.stubGlobal("fetch", fetchMock);
    const form = new FormData();
    form.set("file", new Blob(["%PDF-1.4"], { type: "application/pdf" }), "proof.pdf");
    await apiFetch("/v1/me/credentials/c1/proof", { method: "POST", form, getToken: token });
    const [, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(init.body).toBe(form);
    expect(new Headers(init.headers).get("Content-Type")).toBeNull();
    expect(new Headers(init.headers).get("Authorization")).toBe("Bearer tok");
  });
});
