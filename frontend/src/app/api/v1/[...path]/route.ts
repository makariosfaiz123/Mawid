import { revalidateTag } from "next/cache";
import { cookies } from "next/headers";
import type { NextRequest } from "next/server";
import { BUSINESS_TAG } from "@/lib/api/business.server";
import { ACCESS_COOKIE } from "@/lib/session/names";
import { allowedApiPath, isSameOrigin } from "@/lib/session/rules";
import { callApi, forward, problem } from "@/lib/session/server";

export const maxDuration = 60;

/**
 * The owner's API under this site's own address. The page calls the same paths as the API, and the access token is
 * added here, out of reach of the page. Without a token the answer is 401 and the browser refreshes the session.
 */
async function handle(
  request: NextRequest,
  { params }: RouteContext<"/api/v1/[...path]">,
) {
  const path = allowedApiPath((await params).path);
  if (!path) return problem(404, "not_found");

  const changes = request.method !== "GET";
  if (changes && !isSameOrigin(request.headers)) {
    return problem(403, "forbidden");
  }

  const token = (await cookies()).get(ACCESS_COOKIE)?.value;
  if (!token) return problem(401, "unauthorized");

  const headers = new Headers({ Authorization: `Bearer ${token}` });
  for (const name of ["Content-Type", "Idempotency-Key"]) {
    const value = request.headers.get(name);
    if (value) headers.set(name, value);
  }
  const response = await callApi(path + request.nextUrl.search, {
    method: request.method,
    headers,
    body: changes ? (await request.text()) || undefined : undefined,
  });

  // The public page keeps shop details for a moment; what the owner just saved must be there on the next visit.
  if (changes && response.ok) revalidateTag(BUSINESS_TAG, { expire: 0 });
  return forward(response);
}

export { handle as DELETE, handle as GET, handle as POST, handle as PUT };
