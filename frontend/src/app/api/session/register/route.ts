import { isSameOrigin } from "@/lib/session/rules";
import { problem, signIn } from "@/lib/session/server";

export const maxDuration = 60;

export async function POST(request: Request) {
  if (!isSameOrigin(request.headers)) return problem(403, "forbidden");
  return signIn("/api/v1/auth/register", request);
}
