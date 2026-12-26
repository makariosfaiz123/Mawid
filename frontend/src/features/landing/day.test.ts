import assert from "node:assert/strict";
import { test } from "node:test";
import { hourOf, hourUnder, nearest, skyAt, sunAt } from "./day.ts";

test("a time on the clock becomes a position that leads back to the same time", () => {
  for (const rtl of [true, false]) {
    for (const time of ["09:15", "10:30", "15:00", "19:45"]) {
      const hour = hourOf(time);
      assert.ok(Math.abs(hourUnder(sunAt(hour, rtl).x, rtl) - hour) < 1e-9);
    }
  }
});

test("the day runs from right to left in Arabic and from left to right in English", () => {
  assert.ok(sunAt(10, true).x > sunAt(18, true).x);
  assert.ok(sunAt(10, false).x < sunAt(18, false).x);
});

test("positions outside the path stay within the day", () => {
  assert.equal(hourUnder(-20, false), 9);
  assert.equal(hourUnder(140, false), 21);
});

test("the nearest bookable time wins, and the sky follows the hour", () => {
  assert.equal(nearest([10, 10.5, 13], 12), 2);
  assert.deepEqual([10, 13, 17, 19].map(skyAt), [
    "morning",
    "noon",
    "dusk",
    "night",
  ]);
});
