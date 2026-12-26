/** The browser may reach these API paths through this site; everything else is refused. */
export function allowedApiPath(segments: readonly string[]): string | null {
  const isPlain = segments.every((part) => /^[A-Za-z0-9-]+$/.test(part));
  if (!isPlain) return null;
  const path = segments.join("/");
  return path === "auth/me" || path.startsWith("owner/")
    ? `/api/v1/${path}`
    : null;
}

/**
 * Cookies are sent by the browser on its own, so a request that changes something must prove that it comes from a page
 * of this site.
 */
export function isSameOrigin(headers: Headers): boolean {
  const site = headers.get("sec-fetch-site");
  if (site) return site === "same-origin";
  const origin = headers.get("origin");
  const host = headers.get("x-forwarded-host") ?? headers.get("host");
  try {
    return origin !== null && new URL(origin).host === host;
  } catch {
    return false;
  }
}

/** Where to go after signing in: only pages of the dashboard, never an address from outside. */
export function safeNext(next: unknown): string {
  return typeof next === "string" &&
    /^\/dashboard(?:\/[A-Za-z0-9-]+)*$/.test(next)
    ? next
    : "/dashboard";
}
