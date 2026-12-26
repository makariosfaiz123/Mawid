import assert from "node:assert/strict";
import { test } from "node:test";
import { normalizeEgyptianMobile } from "./phone.ts";

test("accepts the usual ways to write an Egyptian mobile number", () => {
  for (const input of [
    "01012345678",
    "+201012345678",
    "0020 101 234 5678",
    "20-101-234-5678",
    "(010) 1234 5678",
    "٠١٠١٢٣٤٥٦٧٨",
    "۰۱۰۱۲۳۴۵۶۷۸",
  ]) {
    assert.equal(normalizeEgyptianMobile(input), "+201012345678", input);
  }
});

test("rejects numbers that are not Egyptian mobiles", () => {
  for (const input of [
    "",
    "0223456789",
    "01312345678",
    "0101234567",
    "010123456789",
    "+14155550123",
    "call me",
  ]) {
    assert.equal(normalizeEgyptianMobile(input), null, input);
  }
});
