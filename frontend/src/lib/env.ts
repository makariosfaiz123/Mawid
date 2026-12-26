const withoutTrailingSlash = (url: string) => url.replace(/\/+$/, "");

export const API_BASE_URL = withoutTrailingSlash(
  process.env.NEXT_PUBLIC_API_BASE_URL || "http://localhost:8080",
);

export const SITE_URL = withoutTrailingSlash(
  process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000",
);
