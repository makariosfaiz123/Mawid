import { addDays } from "../../lib/format.ts";

/** Minutes since midnight, in the shop's own time. */
export type Span = { start: number; end: number };

export const HOUR = 60;

/** "10:30" becomes 630. */
export const minutesOf = (time: string) =>
  Number(time.slice(0, 2)) * HOUR + Number(time.slice(3, 5));

/** The seven dates of the week around a date, Saturday first. */
export function weekOf(date: string): string[] {
  const weekday = new Date(`${date}T00:00:00Z`).getUTCDay();
  const saturday = addDays(date, -((weekday + 1) % 7));
  return Array.from({ length: 7 }, (_, index) => addDays(saturday, index));
}

/** A real calendar date in the form the API uses, or null for anything else someone typed into the address. */
export function toDate(text: string | null): string | null {
  if (!text || !/^20\d\d-\d\d-\d\d$/.test(text)) return null;
  const date = new Date(`${text}T00:00:00Z`);
  return !Number.isNaN(date.getTime()) &&
    date.toISOString().slice(0, 10) === text
    ? text
    : null;
}

/**
 * Places appointments that share a time side by side. Each group that overlaps is split into as many lanes as it needs,
 * so an appointment on its own always takes the full width. Expects the spans in order of their start.
 */
export function assignLanes(spans: readonly Span[]) {
  const placed: { lane: number; lanes: number }[] = [];
  let group: number[] = [];
  let ends: number[] = [];

  const closeGroup = () => {
    for (const index of group) placed[index].lanes = ends.length;
    group = [];
    ends = [];
  };

  spans.forEach(({ start, end }, index) => {
    if (ends.every((other) => other <= start)) closeGroup();
    const free = ends.findIndex((other) => other <= start);
    const lane = free === -1 ? ends.length : free;
    ends[lane] = end;
    group.push(index);
    placed[index] = { lane, lanes: 1 };
  });
  closeGroup();
  return placed;
}

/** The whole hours a schedule has to show to fit everything in it. */
export function hourRange(spans: readonly Span[]) {
  if (spans.length === 0) return { from: 9, to: 18 };
  return {
    from: Math.floor(Math.min(...spans.map(({ start }) => start)) / HOUR),
    to: Math.min(
      24,
      Math.ceil(Math.max(...spans.map(({ end }) => end)) / HOUR),
    ),
  };
}

/** What is left of the shown hours once the working hours are taken out. */
export function closedSpans(
  open: readonly Span[],
  range: { from: number; to: number },
): Span[] {
  const closed: Span[] = [];
  let at = range.from * HOUR;
  for (const { start, end } of [...open].sort((a, b) => a.start - b.start)) {
    if (start > at) closed.push({ start: at, end: start });
    at = Math.max(at, end);
  }
  if (at < range.to * HOUR) closed.push({ start: at, end: range.to * HOUR });
  return closed;
}
