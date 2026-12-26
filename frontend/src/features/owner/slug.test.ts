import assert from "node:assert/strict";
import { test } from "node:test";
import { slugProblem, toSlug } from "./slug.ts";

test("typed text becomes an address without fighting the person typing", () => {
  assert.equal(toSlug("My Salon"), "my-salon");
  assert.equal(toSlug("  El_Nokhba  2 "), "el-nokhba-2-");
  assert.equal(toSlug("صالون"), "");
  assert.equal(toSlug("a".repeat(60)).length, 40);
});

test("addresses follow the rules of the API", () => {
  assert.equal(slugProblem("my-salon"), null);
  for (const bad of ["ab", "My-salon", "a--b", "salon-", "-salon", "صالون"]) {
    assert.equal(slugProblem(bad), "slugFormat");
  }
  assert.equal(slugProblem("dashboard"), "slugReserved");
});
