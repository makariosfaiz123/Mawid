import assert from "node:assert/strict";
import { test } from "node:test";
import {
  TIMES,
  copyDay,
  intervalProblem,
  isSameWeek,
  isValidWeek,
  nextInterval,
  toIntervals,
  toWeek,
} from "./hours.ts";

const at = (start: string, end: string) => ({ start, end });

test("hours survive the way to the editor and back, sorted within each day", () => {
  const week = toWeek([
    { dayOfWeek: 0, start: "17:00", end: "21:00" },
    { dayOfWeek: 6, start: "10:00", end: "14:00" },
    { dayOfWeek: 0, start: "10:00", end: "14:00" },
  ]);
  assert.deepEqual(week[0], [at("10:00", "14:00"), at("17:00", "21:00")]);
  assert.deepEqual(week[5], []);
  assert.deepEqual(toIntervals(week), [
    { dayOfWeek: 6, start: "10:00", end: "14:00" },
    { dayOfWeek: 0, start: "10:00", end: "14:00" },
    { dayOfWeek: 0, start: "17:00", end: "21:00" },
  ]);
});

test("the API's quarter hours are offered, and nothing after 23:45", () => {
  assert.equal(TIMES.length, 96);
  assert.equal(TIMES[1], "00:15");
  assert.equal(TIMES.at(-1), "23:45");
});

test("an end before its start is refused", () => {
  assert.equal(intervalProblem([at("10:00", "10:00")], 0), "order");
  assert.equal(intervalProblem([at("12:00", "10:00")], 0), "order");
  assert.equal(intervalProblem([at("10:00", "10:15")], 0), null);
});

test("only the later one of two overlapping intervals is marked", () => {
  const day = [at("10:00", "14:00"), at("13:45", "18:00")];
  assert.equal(intervalProblem(day, 0), null);
  assert.equal(intervalProblem(day, 1), "overlap");

  const touching = [at("10:00", "14:00"), at("14:00", "18:00")];
  assert.equal(intervalProblem(touching, 1), null);

  const same = [at("10:00", "14:00"), at("10:00", "14:00")];
  assert.deepEqual(
    [intervalProblem(same, 0), intervalProblem(same, 1)],
    [null, "overlap"],
  );
});

test("adding hours suggests a second shift and stops when the day is full", () => {
  assert.deepEqual(nextInterval([]), at("10:00", "18:00"));
  assert.deepEqual(nextInterval([at("10:00", "14:00")]), at("15:00", "18:00"));
  assert.deepEqual(nextInterval([at("10:00", "22:00")]), at("23:00", "23:45"));
  assert.equal(nextInterval([at("10:00", "23:00")]), null);
  assert.equal(nextInterval(Array(4).fill(at("10:00", "10:15"))), null);
});

test("copying a day replaces the chosen days only", () => {
  const week = toWeek([
    { dayOfWeek: 0, start: "10:00", end: "18:00" },
    { dayOfWeek: 1, start: "08:00", end: "09:00" },
  ]);
  const copied = copyDay(week, 0, [1, 2]);
  assert.deepEqual(copied[1], [at("10:00", "18:00")]);
  assert.deepEqual(copied[2], [at("10:00", "18:00")]);
  assert.deepEqual(copied[3], []);
  assert.ok(isValidWeek(copied));
  assert.ok(!isSameWeek(week, copied));
  assert.ok(isSameWeek(week, copyDay(week, 0, [])));
});
