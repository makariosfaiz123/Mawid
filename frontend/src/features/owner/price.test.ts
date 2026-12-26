import assert from "node:assert/strict";
import { test } from "node:test";
import { parsePrice } from "./price.ts";

test("prices are read the way people type them", () => {
  assert.equal(parsePrice("150"), 150);
  assert.equal(parsePrice(" 99.5 "), 99.5);
  assert.equal(parsePrice("0"), 0);
  assert.equal(parsePrice("١٥٠٫٥"), 150.5);
  assert.equal(parsePrice("100000"), 100000);
});

test("prices the API would refuse are caught while typing", () => {
  for (const text of ["", "-1", "1.234", "100000.01", "1,500", "abc", "1e3"]) {
    assert.equal(parsePrice(text), null, text);
  }
});
