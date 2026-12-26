import createMiddleware from "next-intl/middleware";
import { NextResponse, type NextRequest } from "next/server";
import { routing } from "./i18n/routing";
import { REFRESH_COOKIE } from "./lib/session/names";

const withLocale = createMiddleware(routing);
const LOCALE_PATH = new RegExp(`^/(${routing.locales.join("|")})(/.*)?$`);

/**
 * Adds the language to addresses and keeps signed-out visitors away from the dashboard. It only looks at whether a
 * session exists; the API decides whether it is valid. Refreshing here would be wrong: several pages can be requested
 * at once, and a refresh token may be used only once.
 */
export default function proxy(request: NextRequest) {
  const [, locale, page = "/"] =
    LOCALE_PATH.exec(request.nextUrl.pathname) ?? [];
  const signedIn = request.cookies.has(REFRESH_COOKIE);

  if (locale && /^\/dashboard(?:\/|$)/.test(page) && !signedIn) {
    const login = new URL(`/${locale}/login`, request.url);
    login.searchParams.set("next", page);
    return NextResponse.redirect(login);
  }
  if (locale && /^\/(?:login|register)$/.test(page) && signedIn) {
    return NextResponse.redirect(new URL(`/${locale}/dashboard`, request.url));
  }
  return withLocale(request);
}

export const config = {
  // Everything except API routes, Next.js internals and files with an extension.
  matcher: "/((?!api|_next|_vercel|.*\\..*).*)",
};
