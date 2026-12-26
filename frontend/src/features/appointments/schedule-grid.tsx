"use client";

import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef } from "react";
import type { OwnerAppointment } from "@/lib/api/appointments";
import { formatClock, formatTime } from "@/lib/format";
import { cn } from "@/lib/utils";
import {
  HOUR,
  assignLanes,
  closedSpans,
  hourRange,
  minutesOf,
  type Span,
} from "./schedule";
import { STATUS_COLOURS, STATUS_ICONS } from "./status";

const HOUR_HEIGHT = 76;
const NOTE_FROM_MINUTES = 40;

export type Column = {
  key: string;
  title: string;
  /** Said under the title, such as "On time off". */
  note?: string;
  isToday?: boolean;
  onTitle?: () => void;
  /** Working hours. Undefined while they are not known, which shades nothing. */
  open?: readonly Span[];
  /** Minutes since midnight, only where the current time belongs. */
  now: number | null;
  items: readonly OwnerAppointment[];
};

export const spanOf = (item: OwnerAppointment): Span => {
  const start = minutesOf(item.localStartTime);
  return { start, end: start + Number(item.service.durationMinutes) };
};

/** The schedule on the wall: a column for each person or day, hours downwards, and a line for the current time. */
export function ScheduleGrid({
  label,
  columns,
  timeZone,
  scrollKey,
  onOpen,
}: {
  label: string;
  columns: readonly Column[];
  timeZone: string;
  /** Another key scrolls to the interesting part again; a refresh of the same day does not. */
  scrollKey: string;
  onOpen: (id: string) => void;
}) {
  const t = useTranslations("owner.schedule");
  const locale = useLocale();
  const scroller = useRef<HTMLDivElement>(null);

  const spans = columns.flatMap(({ items, open = [] }) => [
    ...items.map(spanOf),
    ...open,
  ]);
  const range = hourRange(spans);
  const hours = Array.from(
    { length: range.to - range.from },
    (_, index) => range.from + index,
  );
  const offset = (minutes: number) =>
    ((minutes - range.from * HOUR) / HOUR) * HOUR_HEIGHT;

  const now = columns.find((column) => column.now !== null)?.now ?? null;
  const first = Math.min(
    ...columns.flatMap(({ items }) => items.map((item) => spanOf(item).start)),
  );
  const target = now ?? (Number.isFinite(first) ? first : range.from * HOUR);
  const top = Math.max(0, offset(target) - HOUR_HEIGHT);
  const wanted = useRef(top);
  useEffect(() => {
    wanted.current = top;
  });
  useEffect(() => {
    scroller.current?.scrollTo({ top: wanted.current });
  }, [scrollKey]);

  return (
    <div className="overflow-hidden rounded-3xl bg-card shadow-card">
      <div
        ref={scroller}
        role="region"
        aria-label={label}
        tabIndex={0}
        className="max-h-[max(28rem,calc(100dvh-15rem))] [scrollbar-width:thin] overflow-auto rounded-3xl outline-none focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:ring-inset"
      >
        <div
          className="grid"
          style={{
            gridTemplateColumns: `4.5rem repeat(${columns.length}, minmax(7.5rem, 1fr))`,
          }}
        >
          <div className="sticky start-0 top-0 z-30 border-b bg-card" />
          {columns.map((column) => {
            const title = (
              <>
                <bdi className="block truncate font-semibold">
                  {column.title}
                </bdi>
                {column.note && (
                  <span className="block truncate text-xs text-muted-foreground">
                    {column.note}
                  </span>
                )}
              </>
            );
            return (
              <div
                key={column.key}
                className="sticky top-0 z-20 flex min-h-14 flex-col justify-center border-s border-b bg-card text-center"
              >
                {column.onTitle ? (
                  <button
                    type="button"
                    aria-current={column.isToday ? "date" : undefined}
                    onClick={column.onTitle}
                    className="mx-1 min-h-11 rounded-xl px-1 outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50 aria-[current=date]:bg-sun aria-[current=date]:text-sun-foreground"
                  >
                    {title}
                  </button>
                ) : (
                  <div className="px-2">{title}</div>
                )}
              </div>
            );
          })}

          <div
            aria-hidden
            className="sticky start-0 z-10 bg-card"
            style={{ height: hours.length * HOUR_HEIGHT }}
          >
            {hours.map((hour) => (
              <span
                key={hour}
                className="absolute inset-x-0 pt-1 text-center text-xs text-muted-foreground tabular-nums"
                style={{ top: offset(hour * HOUR) }}
              >
                {formatClock(
                  `${String(hour).padStart(2, "0")}:00`,
                  locale,
                ).replace(":00", "")}
              </span>
            ))}
          </div>
          {columns.map((column) => {
            const lanes = assignLanes(column.items.map(spanOf));
            return (
              <section
                key={column.key}
                aria-label={column.title}
                className="relative overflow-hidden border-s"
                style={{
                  height: hours.length * HOUR_HEIGHT,
                  backgroundImage:
                    "linear-gradient(var(--border) 1px, transparent 1px)",
                  backgroundSize: `100% ${HOUR_HEIGHT}px`,
                }}
              >
                {column.open &&
                  closedSpans(column.open, range).map((closed) => (
                    <div
                      key={closed.start}
                      aria-hidden
                      className="closed-hours absolute inset-x-0"
                      style={{
                        top: offset(closed.start),
                        height: offset(closed.end) - offset(closed.start),
                      }}
                    />
                  ))}
                <ul>
                  {column.items.map((item, index) => {
                    const { start, end } = spanOf(item);
                    const { lane, lanes: count } = lanes[index];
                    const Icon = STATUS_ICONS[item.status];
                    const time = formatTime(item.startUtc, timeZone, locale);
                    const isTall = end - start >= NOTE_FROM_MINUTES;
                    return (
                      <li
                        key={item.id}
                        className="@container absolute p-0.5"
                        style={{
                          insetInlineStart: `${(lane / count) * 100}%`,
                          width: `${100 / count}%`,
                          top: offset(start),
                          height: offset(end) - offset(start),
                        }}
                      >
                        <button
                          type="button"
                          onClick={() => onOpen(item.id)}
                          title={`${time} ${item.customer.name}`}
                          className={cn(
                            "relative flex size-full gap-x-1.5 overflow-hidden rounded-lg px-2 text-start text-sm leading-tight outline-none hover:brightness-95 focus-visible:ring-3 focus-visible:ring-ring/60 dark:hover:brightness-110",
                            isTall ? "flex-col py-1.5" : "items-center",
                            STATUS_COLOURS[item.status],
                          )}
                        >
                          <span className="sr-only">
                            {t("itemLabel", {
                              time,
                              name: item.customer.name,
                              service: item.service.name,
                              staff: item.staff.name,
                              status: t(`status.${item.status}`),
                            })}
                          </span>
                          <span
                            aria-hidden
                            className="flex min-w-0 items-center gap-1 font-semibold"
                          >
                            {item.status !== "Confirmed" && (
                              <Icon className="size-3.5 shrink-0" />
                            )}
                            <span className="truncate">
                              <bdi>{item.customer.name}</bdi>
                            </span>
                          </span>
                          <span
                            aria-hidden
                            className={cn(
                              "min-w-0 truncate text-[0.8rem]",
                              !isTall && "@max-[11rem]:hidden",
                            )}
                          >
                            <bdi>{item.service.name}</bdi>
                          </span>
                        </button>
                      </li>
                    );
                  })}
                </ul>
                {column.now !== null &&
                  column.now >= range.from * HOUR &&
                  column.now <= range.to * HOUR && (
                    <div
                      aria-hidden
                      className="pointer-events-none absolute inset-x-0 flex -translate-y-1/2 items-center"
                      style={{ top: offset(column.now) }}
                    >
                      <span className="-ms-1 size-2.5 shrink-0 rounded-full bg-coral" />
                      <span className="h-0.5 flex-1 bg-coral" />
                    </div>
                  )}
              </section>
            );
          })}
        </div>
      </div>
    </div>
  );
}
