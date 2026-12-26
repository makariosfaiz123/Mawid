/** Address rules of the API (docs/spec/02). They are repeated here only to answer while the owner is typing. */
const FORMAT = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const RESERVED = new Set([
  "api",
  "admin",
  "b",
  "auth",
  "www",
  "app",
  "login",
  "register",
  "dashboard",
  "health",
  "hubs",
  "internal",
  "static",
]);

export const SLUG_MAX = 40;

export type SlugProblem = "slugFormat" | "slugReserved";

export function slugProblem(slug: string): SlugProblem | null {
  if (slug.length < 3 || slug.length > SLUG_MAX || !FORMAT.test(slug)) {
    return "slugFormat";
  }
  return RESERVED.has(slug) ? "slugReserved" : null;
}

/** Turns what was typed into something close to a valid address: "My Salon" becomes "my-salon". */
export function toSlug(text: string) {
  return text
    .toLowerCase()
    .replace(/[\s_]+/g, "-")
    .replace(/[^a-z0-9-]/g, "")
    .replace(/-{2,}/g, "-")
    .replace(/^-/, "")
    .slice(0, SLUG_MAX);
}
