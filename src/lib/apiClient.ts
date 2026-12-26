/**
 * The one client for the Job Rotator API. Every call carries the signed-in
 * person's Clerk token and every failure arrives as an ApiFailure, whether
 * the API refused it (the {ok:false,message,errors?} envelope), answered
 * with something else, or could not be reached at all (status 0).
 *
 * The token getter is injected rather than imported: hooks and actions run
 * client-side, and Clerk's getToken only exists inside React. Either pass
 * `getToken` per call, or register one with setTokenGetter (the data hooks do).
 */

/** A token getter, as Clerk's useAuth().getToken returns. */
export type GetToken = () => Promise<string | null>;

export class ApiFailure extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly errors?: Record<string, string>,
  ) {
    super(message);
    this.name = "ApiFailure";
  }
}

export type ApiInit = Omit<RequestInit, "body"> & {
  /** Sent as the JSON body. */
  json?: unknown;
  /** Sent as a multipart body (file uploads). The browser sets the content type and boundary. */
  form?: FormData;
  /** Overrides the registered getter for this call. */
  getToken?: GetToken;
  /** False for public routes: no token is fetched or sent. */
  auth?: boolean;
};

let registered: GetToken | null = null;

/** Registers the getter used when a call does not bring its own. */
export function setTokenGetter(getToken: GetToken | null) {
  registered = getToken;
}

/** Read on each call (Next inlines it at build time), so tests can set it. */
function apiBase() {
  return (process.env.NEXT_PUBLIC_API_URL ?? "").replace(/\/+$/, "");
}

type Body = { ok?: boolean; message?: string; errors?: Record<string, string> };

/** Sends the request with the caller's token. Fails with status 0 when nothing answered. */
async function request(path: string, init: ApiInit) {
  const { json, form, getToken, auth = true, headers, ...rest } = init;
  const base = apiBase();
  // Without a base URL the request would hit this site and get its 404 page, which must not read as an API answer.
  if (!base) throw new ApiFailure(0, "Job Rotator is not connected to its API yet. Please try again later.");

  const out = new Headers(headers);
  if (auth) {
    const token = await (getToken ?? registered)?.();
    if (!token) throw new ApiFailure(401, "Please sign in again.");
    out.set("Authorization", `Bearer ${token}`);
  }
  if (json !== undefined) out.set("Content-Type", "application/json");

  try {
    const body = form ?? (json === undefined ? undefined : JSON.stringify(json));
    return await fetch(`${base}${path}`, { ...rest, headers: out, body });
  } catch {
    throw new ApiFailure(0, "We could not reach Job Rotator. Check your connection and try again.");
  }
}

function refused(status: number, body: Body | null) {
  return new ApiFailure(status, body?.message ?? "Something went wrong. Please try again.", body?.errors);
}

export async function apiFetch<T = { ok: true }>(path: string, init: ApiInit = {}): Promise<T> {
  const res = await request(path, init);
  const body = (await res.json().catch(() => null)) as (Body & Record<string, unknown>) | null;
  if (res.ok && body?.ok !== false) return (body ?? { ok: true }) as T;
  throw refused(res.status, body);
}

/** A file the API sends as itself (a resume, a proof, a receipt), with its type. A refusal still arrives as an ApiFailure. */
export async function apiFile(path: string, init: ApiInit = {}): Promise<Blob> {
  const res = await request(path, init);
  // Whatever answers with JSON is not the file, whatever its status says.
  if (!res.ok || res.headers.get("Content-Type")?.includes("json"))
    throw refused(res.status, (await res.json().catch(() => null)) as Body | null);
  try {
    return await res.blob();
  } catch {
    throw new ApiFailure(0, "The file did not finish downloading. Check your connection and try again.");
  }
}
