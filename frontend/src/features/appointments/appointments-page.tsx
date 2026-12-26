"use client";

import { useQueries, useQuery } from "@tanstack/react-query";
import {
  CalendarSearchIcon,
  ChevronLeftIcon,
  ChevronRightIcon,
  PlusIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Select } from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { EmptyState } from "@/features/owner/empty-state";
import { useOwner } from "@/features/owner/owner-context";
import { PageHeading } from "@/features/owner/page-heading";
import { useMediaQuery } from "@/hooks/use-media-query";
import { useNow } from "@/hooks/use-now";
import {
  appointmentsQuery,
  isCancelled,
  type OwnerAppointment,
} from "@/lib/api/appointments";
import {
  businessQuery,
  hoursQuery,
  servicesQuery,
  staffQuery,
  timeOffQuery,
} from "@/lib/api/owner";
import {
  addDays,
  formatDate,
  formatDateParts,
  formatDateRange,
  formatNumber,
  localDateOf,
  localTimeOf,
} from "@/lib/format";
import { cn } from "@/lib/utils";
import { AppointmentList } from "./appointment-list";
import { AppointmentSheet } from "./appointment-sheet";
import { BookingDialog } from "./booking-dialog";
import { minutesOf, weekOf, type Span } from "./schedule";
import { ScheduleGrid, type Column } from "./schedule-grid";
import { SHOWN, useScheduleAddress, type Shown } from "./use-schedule-address";

const isShown = (item: OwnerAppointment, shown: Shown) =>
  shown === "current"
    ? !isCancelled(item.status)
    : shown === "cancelled"
      ? isCancelled(item.status)
      : item.status === shown;

const weekdayOf = (date: string) => new Date(`${date}T00:00:00Z`).getUTCDay();

/** Who works when, from the hours and the time off of each person. */
function useWorkingTimes(staffIds: readonly string[]) {
  const hours = useQueries({ queries: staffIds.map((id) => hoursQuery(id)) });
  const timeOff = useQueries({
    queries: staffIds.map((id) => timeOffQuery(id)),
  });

  return (staffId: string, date: string) => {
    const index = staffIds.indexOf(staffId);
    const week = hours[index]?.data;
    const away = timeOff[index]?.data;
    if (!week || !away) return undefined;
    const open: Span[] = week
      .filter((interval) => interval.dayOfWeek === weekdayOf(date))
      .map(({ start, end }) => ({
        start: minutesOf(start),
        end: minutesOf(end),
      }));
    const isAway = away.some(
      ({ startDate, endDate }) => startDate <= date && date <= endDate,
    );
    return { open: isAway ? [] : open, isAway: isAway && open.length > 0 };
  };
}

function WeekStrip({
  dates,
  date,
  today,
  countOf,
  onSelect,
}: {
  dates: readonly string[];
  date: string;
  today: string;
  /** Undefined while the appointments are loading. */
  countOf: (date: string) => number | undefined;
  onSelect: (date: string) => void;
}) {
  const t = useTranslations("owner.schedule");
  const locale = useLocale();
  return (
    <ul className="grid grid-cols-7 gap-1 sm:gap-2">
      {dates.map((day) => {
        const { weekday, initial, day: number } = formatDateParts(day, locale);
        const count = countOf(day);
        const name = formatDate(day, locale);
        return (
          <li key={day}>
            <button
              type="button"
              aria-pressed={day === date}
              aria-current={day === today ? "date" : undefined}
              onClick={() => onSelect(day)}
              className="group relative flex min-h-19 w-full flex-col items-center justify-center gap-0.5 rounded-2xl transition-colors outline-none hover:bg-card focus-visible:ring-3 focus-visible:ring-ring/50 aria-pressed:bg-sun aria-pressed:text-sun-foreground"
            >
              <span className="sr-only">
                {count === undefined
                  ? name
                  : t("dayLabel", {
                      date: name,
                      count: t("count", {
                        count,
                        value: formatNumber(count, locale),
                      }),
                    })}
              </span>
              <span
                aria-hidden
                className={cn(
                  "text-xs text-muted-foreground group-aria-pressed:text-sun-foreground sm:text-sm",
                  day === today && "font-bold text-foreground",
                )}
              >
                <span className="sm:hidden">{initial}</span>
                <span className="hidden sm:inline">
                  {day === today ? t("today") : weekday}
                </span>
              </span>
              <span
                aria-hidden
                className="font-heading text-xl font-bold tabular-nums"
              >
                {number}
              </span>
              <span
                aria-hidden
                className={cn(
                  "h-5 min-w-5 rounded-full px-1.5 text-xs leading-5 font-semibold tabular-nums",
                  !!count &&
                    "bg-primary text-primary-foreground group-aria-pressed:bg-sun-foreground group-aria-pressed:text-sun",
                )}
              >
                {!!count && formatNumber(count, locale)}
              </span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}

export function AppointmentsPage() {
  const t = useTranslations("owner.schedule");
  const locale = useLocale();
  const { business } = useOwner();
  const now = useNow();
  const isWide = useMediaQuery("(min-width: 64rem)");
  const [address, update] = useScheduleAddress();

  const saved = useQuery(businessQuery);
  const staffList = useQuery(staffQuery);
  const services = useQuery(servicesQuery);
  const timeZone = saved.data?.timeZoneId ?? "Africa/Cairo";
  const today = localDateOf(now, timeZone);
  const nowMinutes = minutesOf(localTimeOf(now, timeZone));
  const date = address.date ?? today;
  const dates = weekOf(date);

  const appointments = useQuery({
    ...appointmentsQuery(dates[0], dates[6]),
    enabled: saved.isSuccess,
  });

  const staff = staffList.data ?? [];
  const active = staff.filter((person) => person.isActive);
  const workingTimes = useWorkingTimes(active.map((person) => person.id));
  const staffId = staff.some((person) => person.id === address.staffId)
    ? address.staffId
    : null;

  const matching = (appointments.data ?? []).filter(
    (item) =>
      isShown(item, address.shown) && (!staffId || item.staff.id === staffId),
  );
  const onDay = (day: string) =>
    matching.filter((item) => item.localDate === day);
  const visible = address.view === "day" ? onDay(date) : matching;

  const failed = [saved, staffList, services, appointments].find(
    (query) => query.isError && !query.data,
  );
  const isPending =
    saved.isPending ||
    staffList.isPending ||
    services.isPending ||
    appointments.isPending;
  const isFiltered = staffId !== null || address.shown !== "current";

  const open = (openId: string) => update({ openId });
  const move = (days: number) => update({ date: addDays(date, days) });
  const people = active.filter((person) => !staffId || person.id === staffId);

  const dayColumns = (): Column[] => {
    const items = onDay(date);
    // Someone archived keeps a column on the days they still have appointments.
    const shown = staff.filter(
      (person) =>
        people.includes(person) ||
        items.some((item) => item.staff.id === person.id),
    );
    return shown.map((person) => {
      const times = workingTimes(person.id, date);
      return {
        key: person.id,
        title: person.name,
        note: !times
          ? undefined
          : times.isAway
            ? t("away")
            : times.open.length === 0
              ? t("closed")
              : undefined,
        open: times?.open,
        now: date === today ? nowMinutes : null,
        items: items.filter((item) => item.staff.id === person.id),
      };
    });
  };

  const weekColumns = (): Column[] =>
    dates.map((day) => {
      const times = people.map((person) => workingTimes(person.id, day));
      const { weekday, day: number } = formatDateParts(day, locale);
      return {
        key: day,
        title: `${weekday} ${number}`,
        isToday: day === today,
        onTitle: () => update({ view: "day", date: day }),
        open: times.some((time) => !time)
          ? undefined
          : times.flatMap((time) => time?.open ?? []),
        now: day === today ? nowMinutes : null,
        items: onDay(day),
      };
    });

  const heading = (day: string) =>
    day === today
      ? t("todayDate", { date: formatDate(day, locale) })
      : formatDate(day, locale);

  const content = () => {
    if (failed) {
      return (
        <LoadFailed
          error={failed.error}
          onRetry={() =>
            [saved, staffList, services, appointments].forEach(
              (query) => query.isError && query.refetch(),
            )
          }
        />
      );
    }
    if (isPending) {
      return (
        <div aria-busy className="flex flex-col gap-2.5">
          <Skeleton className="h-20 rounded-2xl" />
          <Skeleton className="h-20 rounded-2xl" />
          <Skeleton className="h-20 rounded-2xl" />
        </div>
      );
    }
    if (visible.length === 0) {
      return (
        <EmptyState
          slug={business.slug}
          title={
            isFiltered
              ? t("emptyFilter")
              : address.view === "day"
                ? t("emptyDay")
                : t("emptyWeek")
          }
          text={isFiltered ? t("emptyFilterText") : t("emptyText")}
        >
          {isFiltered ? (
            <Button
              variant="outline"
              onClick={() => update({ staffId: null, shown: "current" })}
            >
              {t("clearFilters")}
            </Button>
          ) : (
            <Button
              variant="sun"
              size="lg"
              onClick={() => update({ isBooking: true })}
            >
              {t("new")}
            </Button>
          )}
        </EmptyState>
      );
    }
    if (isWide) {
      return (
        <ScheduleGrid
          label={t("gridLabel")}
          columns={address.view === "day" ? dayColumns() : weekColumns()}
          timeZone={timeZone}
          scrollKey={`${address.view}${dates[0]}${address.view === "day" ? date : ""}`}
          onOpen={open}
        />
      );
    }
    if (address.view === "day") {
      return (
        <AppointmentList
          items={visible}
          timeZone={timeZone}
          now={date === today ? now : undefined}
          onOpen={open}
        />
      );
    }
    return (
      <div className="flex flex-col gap-7">
        {dates
          .filter((day) => onDay(day).length > 0)
          .map((day) => (
            <section key={day}>
              <h2 className="mb-3 text-lg font-bold">{heading(day)}</h2>
              <AppointmentList
                items={onDay(day)}
                timeZone={timeZone}
                now={day === today ? now : undefined}
                onOpen={open}
              />
            </section>
          ))}
      </div>
    );
  };

  return (
    <>
      <PageHeading title={t("title")} text={t("text")}>
        <Button
          size="lg"
          variant="sun"
          disabled={isPending || !!failed}
          onClick={() => update({ isBooking: true })}
        >
          <PlusIcon aria-hidden />
          {t("new")}
        </Button>
      </PageHeading>

      <div className="mb-4 flex flex-wrap items-center gap-x-4 gap-y-3">
        <div
          role="group"
          aria-label={t("viewLabel")}
          className="flex rounded-xl bg-muted p-1"
        >
          {(["day", "week"] as const).map((view) => (
            <button
              key={view}
              type="button"
              aria-pressed={address.view === view}
              onClick={() => update({ view })}
              className="h-11 min-w-16 rounded-lg px-4 font-medium transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50 aria-pressed:bg-card aria-pressed:font-semibold aria-pressed:shadow-sm"
            >
              {t(view)}
            </button>
          ))}
        </div>
        <div className="flex items-center gap-1">
          <Button
            variant="ghost"
            size="icon"
            aria-label={t("previousWeek")}
            onClick={() => move(-7)}
          >
            <ChevronLeftIcon aria-hidden className="size-5 rtl:-scale-x-100" />
          </Button>
          <Button
            variant="ghost"
            size="icon"
            aria-label={t("nextWeek")}
            onClick={() => move(7)}
          >
            <ChevronRightIcon aria-hidden className="size-5 rtl:-scale-x-100" />
          </Button>
          <Button
            variant="outline"
            className="ms-1 bg-card"
            disabled={date === today}
            onClick={() => update({ date: null })}
          >
            {t("today")}
          </Button>
        </div>
        <div className="grid w-full grid-cols-2 gap-3 sm:ms-auto sm:w-auto sm:grid-cols-[10rem_12rem]">
          <Select
            aria-label={t("staffFilter")}
            value={staffId ?? ""}
            onChange={(event) =>
              update({ staffId: event.target.value || null }, true)
            }
          >
            <option value="">{t("allStaff")}</option>
            {staff.map((person) => (
              <option key={person.id} value={person.id}>
                {person.name}
              </option>
            ))}
          </Select>
          <Select
            aria-label={t("statusFilter")}
            value={address.shown}
            onChange={(event) =>
              update({ shown: event.target.value as Shown }, true)
            }
          >
            {SHOWN.map((shown) => (
              <option key={shown} value={shown}>
                {t(`statuses.${shown}`)}
              </option>
            ))}
          </Select>
        </div>
      </div>

      <div className="mb-3 flex items-center justify-between gap-3">
        <h2 aria-live="polite" className="text-xl font-bold">
          {address.view === "day"
            ? heading(date)
            : formatDateRange(dates[0], dates[6], locale)}
        </h2>
        <span className="relative flex size-11 shrink-0 items-center justify-center rounded-lg border bg-card focus-within:border-ring focus-within:ring-3 focus-within:ring-ring/50 hover:bg-muted">
          <CalendarSearchIcon aria-hidden className="size-5" />
          <input
            type="date"
            aria-label={t("pickDate")}
            title={t("pickDate")}
            value={date}
            onClick={(event) => event.currentTarget.showPicker()}
            onChange={(event) =>
              event.target.value && update({ date: event.target.value })
            }
            className="absolute inset-0 size-full cursor-pointer opacity-0"
          />
        </span>
      </div>
      {address.view === "day" && (
        <div className="mb-6">
          <WeekStrip
            dates={dates}
            date={date}
            today={today}
            countOf={(day) =>
              appointments.data ? onDay(day).length : undefined
            }
            onSelect={(day) => update({ date: day })}
          />
        </div>
      )}
      {content()}

      <AppointmentSheet
        id={address.openId}
        timeZone={timeZone}
        now={now}
        onClose={() => update({ openId: null }, true)}
      />
      {address.isBooking && !isPending && services.data && (
        <BookingDialog
          services={services.data}
          staff={staff}
          initial={{ date: date < today ? today : date, staffId }}
          isPaused={saved.data?.isActive === false}
          timeZone={timeZone}
          onClose={() => update({ isBooking: false }, true)}
          onBooked={(booking) =>
            update(
              {
                isBooking: false,
                date: localDateOf(booking.startUtc, timeZone),
              },
              true,
            )
          }
        />
      )}
    </>
  );
}
