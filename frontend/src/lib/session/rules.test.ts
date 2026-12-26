import assert from "node:assert/strict";
import { test } from "node:test";
import { allowedApiPath, isSameOrigin, safeNext } from "./rules.ts";

test("only the owner's API is reachable through the site", () => {
  assert.equal(allowedApiPath(["auth", "me"]), "/api/v1/auth/me");
  assert.equal(
    allowedApiPath(["owner", "staff", "01a2-b3", "services"]),
    "/api/v1/owner/staff/01a2-b3/services",
  );
  for (const path of [
    ["auth", "refresh"],
    ["auth", "login"],
    ["owner"],
    ["owner", "..", "auth", "refresh"],
    ["owner", "%2e%2e"],
    ["owner/../auth"],
    ["public", "businesses"],
    [],
  ]) {
    assert.equal(allowedApiPath(path), null, path.join("/"));
  }
});

test("a change is accepted only from a page of this site", () => {
  const from = (headers: Record<string, string>) =>
    isSameOrigin(new Headers(headers));
  assert.equal(from({ "sec-fetch-site": "same-origin" }), true);
  assert.equal(from({ "sec-fetch-site": "cross-site" }), false);
  assert.equal(from({ "sec-fetch-site": "same-site" }), false);
  assert.equal(from({ origin: "https://mawid.app", host: "mawid.app" }), true);
  assert.equal(from({ origin: "https://evil.app", host: "mawid.app" }), false);
  assert.equal(from({ origin: "null", host: "mawid.app" }), false);
  assert.equal(from({ host: "mawid.app" }), false);
});

test("signing in never leads outside the dashboard", () => {
  assert.equal(safeNext("/dashboard/staff"), "/dashboard/staff");
  for (const next of [
    "https://evil.app",
    "//evil.app",
    "/dashboard/../../evil",
    "/dashboard//evil.app",
    "/login",
    undefined,
    ["/dashboard"],
  ]) {
    assert.equal(safeNext(next), "/dashboard");
  }
});
