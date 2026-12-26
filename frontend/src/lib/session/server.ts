import "server-only";
import { cookies } from "next/headers";
import type { Schemas } from "@/lib/api/client";
import { NETWORK_ERROR } from "@/lib/api/errors";
import { API_BASE_URL } from "@/lib/env";
import { ACCESS_COOKIE, REFRESH_COOKIE } from "./names";

type Tokens = Schemas["AuthResponse"];

const cookieOptions = {
  httpOnly: true,
  sameSite: "lax",
  secure: process.env.NODE_ENV === "production",
  path: "/",
} as const;

/** The cookie goes away a little before its token does, so having the cookie means the token still works. */
const EARLY_SECONDS = 20;

const secondsUntil = (instant: string) =>
  Math.floor((Date.parse(instant) - Date.now()) / 1000);

export async function startSession(tokens: Tokens) {
  const jar = await cookies();
  jar.set(ACCESS_COOKIE, tokens.accessToken, {
    ...cookieOptions,
    maxAge: Math.max(
      1,
      secondsUntil(tokens.accessTokenExpiresAtUtc) - EARLY_SECONDS,
    ),
  });
  jar.set(REFRESH_COOKIE, tokens.refreshToken, {
    ...cookieOptions,
    maxAge: Math.max(1, secondsUntil(tokens.refreshTokenExpiresAtUtc)),
  });
}

export async function endSession() {
  const jar = await cookies();
  jar.delete(ACCESS_COOKIE);
  jar.delete(REFRESH_COOKIE);
}

export const problem = (status: number, code: string) =>
  Response.json(
    { status, code },
    { status, headers: { "Cache-Control": "no-store" } },
  );

/** Calls the API, or answers 503 when it cannot be reached: the free host sleeps, which must never sign anyone out. */
export async function callApi(path: string, init: RequestInit) {
  try {
    return await fetch(`${API_BASE_URL}${path}`, {
      ...init,
      cache: "no-store",
      redirect: "manual",
    });
  } catch {
    return problem(503, NETWORK_ERROR);
  }
}

export const postJson = (path: string, body: unknown) =>
  callApi(path, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });

/** Passes an API answer on to the browser without its headers, except the ones that matter. */
export function forward(response: Response) {
  const headers = new Headers({ "Cache-Control": "no-store" });
  for (const name of ["Content-Type", "Retry-After"]) {
    const value = response.headers.get(name);
    if (value) headers.set(name, value);
  }
  return new Response(response.status === 204 ? null : response.body, {
    status: response.status,
    headers,
  });
}

/** Signs in or registers: the tokens go into cookies and only the user's details reach the page. */
export async function signIn(path: string, request: Request) {
  const body: unknown = await request.json().catch(() => null);
  const response = await postJson(path, body ?? {});
  if (!response.ok) return forward(response);
  const tokens: Tokens = await response.json();
  await startSession(tokens);
  return Response.json(
    { user: tokens.user },
    { headers: { "Cache-Control": "no-store" } },
  );
}
