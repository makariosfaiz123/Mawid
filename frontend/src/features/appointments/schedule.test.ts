import assert from "node:assert/strict";
import { test } from "node:test";
import {
  assignLanes,
  closedSpans,
  hourRange,
  minutesOf,
  toDate,
  weekOf,
} from "./schedule.ts";

const span = (start: string, end: string) => ({
  start: minutesOf(start),
  end: minutesOf(end),
});

test("a week starts on Saturday, also across months and years", () => {
  const week = weekOf("2026-12-29");
  assert.equal(week[0], "2026-12-26");
  assert.equal(week[6], "2027-01-01");
  assert.deepEqual(weekOf("2026-12-26"), week);
  assert.deepEqual(weekOf("2027-01-01"), week);
  assert.equal(weekOf("2027-01-02")[0], "2027-01-02");
});

test("only real dates are taken from the address", () => {
  assert.equal(toDate("2026-12-29"), "2026-12-29");
  for (const text of [null, "", "2026-02-30", "2026-13-01", "29-12-2026"]) {
    assert.equal(toDate(text), null);
  }
});

test("appointments at the same time share the width, the others keep all of it", () => {
  assert.deepEqual(
    assignLanes([
      span("10:00", "11:00"),
      span("10:30", "11:30"),
      span("11:00", "12:00"), // the first lane is free again, but the group still needs two
      span("12:00", "12:30"),
    ]),
    [
      { lane: 0, lanes: 2 },
      { lane: 1, lanes: 2 },
      { lane: 0, lanes: 2 },
      { lane: 0, lanes: 1 },
    ],
  );
  assert.deepEqual(assignLanes([]), []);
});

test("the schedule shows whole hours around everything in it", () => {
  assert.deepEqual(
    hourRange([span("10:15", "10:45"), span("17:30", "20:15")]),
    {
      from: 10,
      to: 21,
    },
  );
  assert.deepEqual(hourRange([]), { from: 9, to: 18 });
});

test("breaks and the time before opening count as closed", () => {
  const range = { from: 9, to: 18 };
  assert.deepEqual(
    closedSpans([span("14:00", "18:00"), span("10:00", "13:00")], range),
    [span("09:00", "10:00"), span("13:00", "14:00")],
  );
  assert.deepEqual(closedSpans([], range), [span("09:00", "18:00")]);
  assert.deepEqual(closedSpans([span("08:00", "19:00")], range), []);
});
