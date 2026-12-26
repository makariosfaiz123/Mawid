import createClient from "openapi-fetch";
import { ApiError, NETWORK_ERROR, toApiError } from "@/lib/api/errors";
import { trackPending } from "@/lib/api/pending";
import type { paths } from "@/lib/api/schema";
import { SITE_URL } from "@/lib/env";
import { leaveTo } from "./leave";

const LOCK = "mawid-session-refresh";

/** Leaves the page, and keeps whoever is waiting for an answer waiting until it is gone. */
function leave(path: string) {
  leaveTo(path);
  return new Promise<never>(() => undefined);
}

let refreshing: Promise<Response> | undefined;

async function sendRefresh(): Promise<Response> {
  const send = () => fetch("/api/session/refresh", { method: "POST" });
  return navigator.locks ? await navigator.locks.request(LOCK, send) : send();
}

/** Refreshes the session once, however many requests of however many tabs found it expired. */
function refreshSession(): Promise<Response> {
  refreshing ??= sendRefresh().finally(() => {
    refreshing = undefined;
  });
  return refreshing;
}

async function sessionFetch(request: Request) {
  const again = request.clone();
  const response = await fetch(request);
  if (response.status !== 401) return response;

  const refreshed = await refreshSession();
  if (refreshed.status === 401) {
    const page = window.location.pathname.replace(/^\/(?:ar|en)/, "");
    return leave(`/login?ended=1&next=${encodeURIComponent(page)}`);
  }
  // Anything else means the API could not be asked. The answer explains it and the session is kept.
  return refreshed.ok ? fetch(again) : refreshed.clone();
}

/** Typed client for the owner's endpoints. It talks to this site, which adds the token. */
export const ownerClient = createClient<paths>({
  baseUrl: typeof window === "undefined" ? SITE_URL : "",
  fetch: (request) => trackPending(() => sessionFetch(request)),
});

/** A short-lived access token for the live connection, the only thing that talks to the API without this site between. */
export async function hubToken(): Promise<string> {
  const response = await sessionFetch(
    new Request("/api/session/hub-token", { method: "POST" }),
  );
  if (!response.ok) throw toApiError(response.status, null);
  return ((await response.json()) as { token: string }).token;
}

/** For answers without a body, such as a delete. */
export async function complete(
  call: Promise<{ error?: unknown; response: Response }>,
): Promise<void> {
  let result;
  try {
    result = await call;
  } catch {
    throw new ApiError(0, NETWORK_ERROR);
  }
  if (!result.response.ok) {
    throw toApiError(result.response.status, result.error);
  }
}

async function post(action: "login" | "register", body: unknown) {
  let response: Response;
  try {
    response = await trackPending(() =>
      fetch(`/api/session/${action}`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(body),
      }),
    );
  } catch {
    throw new ApiError(0, NETWORK_ERROR);
  }
  if (!response.ok) {
    throw toApiError(response.status, await response.json().catch(() => null));
  }
}

export const signIn = (body: { email: string; password: string }) =>
  post("login", body);

export const signUp = (body: {
  fullName: string;
  email: string;
  password: string;
}) => post("register", body);

export async function signOut() {
  await fetch("/api/session/logout", { method: "POST" });
  return leave("");
}
