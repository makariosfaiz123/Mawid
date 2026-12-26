import type { WorkingInterval } from "@/lib/api/owner";

/** Weekly working hours as the editor sees them. Times are "HH:mm", so comparing them as text compares them as times. */
export type Interval = { start: string; end: string };
export type Week = Readonly<Record<number, readonly Interval[]>>;

/** 0 is Sunday, as in the API. The working week here starts on Saturday. */
export const WEEK_DAYS = [6, 0, 1, 2, 3, 4, 5] as const;
export const MAX_PER_DAY = 4;
export const USUAL_DAY: Interval = { start: "10:00", end: "18:00" };

const STEP = 15;
const toTime = (minutes: number) =>
  `${String(Math.floor(minutes / 60)).padStart(2, "0")}:${String(minutes % 60).padStart(2, "0")}`;

export const minutesOf = (time: string) =>
  Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5));

/** Every time the API accepts: quarter hours from 00:00 to 23:45. */
export const TIMES = Array.from({ length: (24 * 60) / STEP }, (_, index) =>
  toTime(index * STEP),
);
const LAST = minutesOf(TIMES[TIMES.length - 1]);

const byStart = (a: Interval, b: Interval) => a.start.localeCompare(b.start);

export function toWeek(intervals: readonly WorkingInterval[]): Week {
  return Object.fromEntries(
    WEEK_DAYS.map((day) => [
      day,
      intervals
        .filter((interval) => interval.dayOfWeek === day)
        .map(({ start, end }) => ({ start, end }))
        .sort(byStart),
    ]),
  );
}

export const toIntervals = (week: Week): WorkingInterval[] =>
  WEEK_DAYS.flatMap((dayOfWeek) =>
    [...week[dayOfWeek]]
      .sort(byStart)
      .map((interval) => ({ dayOfWeek, ...interval })),
  );

export type IntervalProblem = "order" | "overlap";

export function intervalProblem(
  day: readonly Interval[],
  index: number,
): IntervalProblem | null {
  const { start, end } = day[index];
  if (start >= end) return "order";
  // Only the later one of two that overlap is marked, so there is one thing to fix.
  const overlaps = day.some(
    (other, position) =>
      position !== index &&
      other.start < end &&
      start < other.end &&
      (other.start < start || (other.start === start && position < index)),
  );
  return overlaps ? "overlap" : null;
}

export const isValidWeek = (week: Week) =>
  WEEK_DAYS.every((day) =>
    week[day].every((_, index) => intervalProblem(week[day], index) === null),
  );

/** A second shift after the last one, with an hour of rest between them. Null when the day has no room for it. */
export function nextInterval(day: readonly Interval[]): Interval | null {
  if (day.length >= MAX_PER_DAY) return null;
  if (day.length === 0) return USUAL_DAY;
  const start = Math.max(...day.map(({ end }) => minutesOf(end))) + 60;
  const end = Math.min(start + 3 * 60, LAST);
  return start < end ? { start: toTime(start), end: toTime(end) } : null;
}

export const copyDay = (
  week: Week,
  from: number,
  to: readonly number[],
): Week => ({
  ...week,
  ...Object.fromEntries(to.map((day) => [day, week[from]])),
});

export const isSameWeek = (a: Week, b: Week) =>
  JSON.stringify(toIntervals(a)) === JSON.stringify(toIntervals(b));
