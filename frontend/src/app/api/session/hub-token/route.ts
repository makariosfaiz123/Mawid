import { cookies } from "next/headers";
import { ACCESS_COOKIE } from "@/lib/session/names";
import { isSameOrigin } from "@/lib/session/rules";
import { problem } from "@/lib/session/server";

/**
 * Hands the page the current access token, only to open the live connection: browsers connect to the API directly for
 * that, and this site cannot stand in between. The token lasts minutes; the refresh token never leaves its cookie.
 */
export async function POST(request: Request) {
  if (!isSameOrigin(request.headers)) return problem(403, "forbidden");
  const token = (await cookies()).get(ACCESS_COOKIE)?.value;
  if (!token) return problem(401, "unauthorized");
  return Response.json({ token }, { headers: { "Cache-Control": "no-store" } });
}
