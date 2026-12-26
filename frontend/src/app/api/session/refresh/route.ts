import { cookies } from "next/headers";
import { ACCESS_COOKIE, REFRESH_COOKIE } from "@/lib/session/names";
import { isSameOrigin } from "@/lib/session/rules";
import {
  endSession,
  forward,
  postJson,
  problem,
  startSession,
} from "@/lib/session/server";

export const maxDuration = 60;

/**
 * Exchanges the refresh token for a new pair. The API treats a token that is used twice as stolen and ends the whole
 * session, so this must run once at a time; the browser takes care of that with a lock shared by all its tabs.
 */
export async function POST(request: Request) {
  if (!isSameOrigin(request.headers)) return problem(403, "forbidden");

  const jar = await cookies();
  // Another tab finished refreshing while this one was waiting for the lock.
  if (jar.has(ACCESS_COOKIE)) return new Response(null, { status: 204 });

  const refreshToken = jar.get(REFRESH_COOKIE)?.value;
  if (!refreshToken) return problem(401, "refresh_token_invalid");

  const response = await postJson("/api/v1/auth/refresh", { refreshToken });
  if (response.ok) {
    await startSession(await response.json());
    return new Response(null, { status: 204 });
  }
  // Only a clear "no" from the API ends the session. A sleeping or failing host does not.
  if (response.status === 401) await endSession();
  return forward(response);
}
