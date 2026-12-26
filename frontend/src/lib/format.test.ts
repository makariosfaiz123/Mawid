import assert from "node:assert/strict";
import { test } from "node:test";
import {
  addDays,
  formatDate,
  formatTime,
  fromCalendarDate,
  localDateOf,
  localTimeOf,
  toCalendarDate,
} from "./format.ts";

const plain = (text: string) => text.replace(/[\u200e\u200f]/g, "");

test("shows times in the business time zone, winter and summer", () => {
  assert.equal(
    formatTime("2026-12-27T08:45:00Z", "Africa/Cairo", "en"),
    "10:45\u00a0am",
  );
  assert.equal(
    formatTime("2026-07-27T08:45:00Z", "Africa/Cairo", "en"),
    "11:45\u00a0am",
  );
});

test("uses Western digits in Arabic", () => {
  assert.equal(
    plain(formatTime("2026-12-27T08:45:00Z", "Africa/Cairo", "ar")),
    "10:45\u00a0ص",
  );
  assert.match(formatDate("2026-12-27", "ar"), /27/);
});

test("takes the calendar date from the business time zone", () => {
  assert.equal(
    localDateOf("2026-12-27T22:30:00Z", "Africa/Cairo"),
    "2026-12-28",
  );
  assert.equal(localDateOf("2026-12-27T22:30:00Z", "UTC"), "2026-12-27");
});

test("adds days across months and years", () => {
  assert.equal(addDays("2026-12-31", 1), "2027-01-01");
  assert.equal(addDays("2028-02-28", 1), "2028-02-29");
});

test("carries a date through the calendar widget unchanged", () => {
  for (const date of ["2026-01-01", "2026-04-24", "2026-12-31"]) {
    assert.equal(fromCalendarDate(toCalendarDate(date)), date);
  }
});

test("the time of day follows the time zone, with midnight as 00", () => {
  assert.equal(localTimeOf("2026-12-28T22:00:00Z", "Africa/Cairo"), "00:00");
  assert.equal(localTimeOf("2026-12-28T13:05:00Z", "Africa/Cairo"), "15:05");
});
