import { cookies } from "next/headers";
import { REFRESH_COOKIE } from "@/lib/session/names";
import { isSameOrigin } from "@/lib/session/rules";
import { endSession, postJson, problem } from "@/lib/session/server";

export const maxDuration = 60;

export async function POST(request: Request) {
  if (!isSameOrigin(request.headers)) return problem(403, "forbidden");

  const refreshToken = (await cookies()).get(REFRESH_COOKIE)?.value;
  // Signing out of this browser always works, even when the API cannot be told about it.
  if (refreshToken) await postJson("/api/v1/auth/logout", { refreshToken });
  await endSession();
  return new Response(null, { status: 204 });
}
