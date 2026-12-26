"use client";

import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { MoonIcon, SunIcon, SunriseIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { arEG, enGB } from "react-day-picker/locale";
import { Button } from "@/components/ui/button";
import { Calendar } from "@/components/ui/calendar";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Skeleton } from "@/components/ui/skeleton";
import { useMediaQuery } from "@/hooks/use-media-query";
import { directionOf } from "@/i18n/routing";
import {
  daysQuery,
  type AvailabilityScope,
  type Business,
  type Slot,
} from "@/lib/api/public";
import {
  addDays,
  formatDate,
  formatTime,
  formatZone,
  fromCalendarDate,
  localDateOf,
  toCalendarDate,
} from "@/lib/format";
import { cn } from "@/lib/utils";

const PARTS = [
  { key: "morning", until: "12:00" },
  { key: "afternoon", until: "17:00" },
  { key: "evening", until: "24:00" },
] as const;

type Part = (typeof PARTS)[number]["key"];

/** Times take the colour of the sky at that hour, so a glance is enough to tell morning from evening. */
const PART_COLOURS: Record<Part, string> = {
  morning: "bg-[#d5ebfb] text-[#16356e] dark:bg-[#25457f] dark:text-[#dcf0fd]",
  afternoon:
    "bg-[#ffe8b5] text-[#5b3a00] dark:bg-[#5a4a29] dark:text-[#ffecc4]",
  evening: "bg-[#dedefa] text-[#2c2b6b] dark:bg-[#3a3c80] dark:text-[#e6e6fc]",
};

function PartIcon({ part }: { part: Part }) {
  const Icon =
    part === "morning"
      ? SunriseIcon
      : part === "afternoon"
        ? SunIcon
        : MoonIcon;
  return <Icon aria-hidden className="size-4.5 text-primary" />;
}

function groupByPart(slots: readonly Slot[]) {
  let from = "00:00";
  return PARTS.map(({ key, until }) => {
    const start = from;
    from = until;
    return {
      key,
      slots: slots.filter(
        (slot) => slot.localTime >= start && slot.localTime < until,
      ),
    };
  }).filter((part) => part.slots.length > 0);
}

/** The free times of one day as buttons, grouped by the part of the day. */
export function Times({
  query,
  timeZone,
  selected,
  empty,
  onSelect,
}: {
  query: UseQueryResult<Slot[]>;
  timeZone: string;
  selected: string | null;
  /** What to say when the day has no free time. */
  empty?: string;
  onSelect: (startUtc: string) => void;
}) {
  const t = useTranslations("booking.time");
  const tCommon = useTranslations("common");
  const locale = useLocale();

  if (query.isError) {
    return (
      <div className="flex flex-col items-start gap-3">
        <p>{t("loadFailed")}</p>
        <Button variant="outline" onClick={() => query.refetch()}>
          {tCommon("retry")}
        </Button>
      </div>
    );
  }
  if (!query.data) {
    return (
      <div aria-busy className="grid grid-cols-3 gap-2">
        <span className="sr-only">{t("loading")}</span>
        {Array.from({ length: 9 }, (_, index) => (
          <Skeleton key={index} className="h-11" />
        ))}
      </div>
    );
  }
  if (query.data.length === 0) {
    return <p className="text-muted-foreground">{empty ?? t("noTimes")}</p>;
  }

  return (
    <div className="flex flex-col gap-5">
      {groupByPart(query.data).map((part) => (
        <section key={part.key} aria-labelledby={`times-${part.key}`}>
          <h4
            id={`times-${part.key}`}
            className="mb-2.5 flex items-center gap-2 text-sm font-semibold"
          >
            <PartIcon part={part.key} />
            {t(part.key)}
          </h4>
          <ul className="grid grid-cols-3 gap-2 sm:grid-cols-4 md:grid-cols-3">
            {part.slots.map((slot) => (
              <li key={slot.startUtc}>
                <button
                  type="button"
                  aria-pressed={slot.startUtc === selected}
                  data-start={slot.startUtc}
                  onClick={() => onSelect(slot.startUtc)}
                  className={cn(
                    "h-12 w-full rounded-xl text-[0.95rem] font-semibold transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
                    slot.startUtc === selected
                      ? "bg-primary text-primary-foreground"
                      : [
                          PART_COLOURS[part.key],
                          "hover:bg-primary hover:text-primary-foreground",
                        ],
                  )}
                >
                  {formatTime(slot.startUtc, timeZone, locale)}
                </button>
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

export function TimeStep({
  business,
  scope,
  date,
  startUtc,
  slots,
  onDateChange,
  onSelect,
}: {
  business: Business;
  scope: AvailabilityScope;
  date: string | null;
  startUtc: string | null;
  slots: UseQueryResult<Slot[]>;
  onDateChange: (date: string) => void;
  onSelect: (startUtc: string) => void;
}) {
  const t = useTranslations("booking.time");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const isWide = useMediaQuery("(min-width: 48rem)");
  const [sheetOpen, setSheetOpen] = useState(false);

  // The calendar covers what the business accepts, counted in its own time zone.
  const today = localDateOf(new Date(), business.timeZoneId);
  const lastDay = addDays(today, Number(business.bookingRules.maxAdvanceDays));
  const [month, setMonth] = useState(() =>
    toCalendarDate(`${(date ?? today).slice(0, 7)}-01`),
  );

  const monthStart = fromCalendarDate(month);
  const monthEnd = fromCalendarDate(
    new Date(month.getFullYear(), month.getMonth() + 1, 0),
  );
  const from = monthStart > today ? monthStart : today;
  const to = monthEnd < lastDay ? monthEnd : lastDay;
  const days = useQuery(daysQuery(scope, from, to));
  const open = new Set(days.data);
  const hasNextMonth = monthEnd < lastDay;

  const times = date && (
    <Times
      query={slots}
      timeZone={business.timeZoneId}
      selected={startUtc}
      onSelect={(value) => {
        setSheetOpen(false);
        onSelect(value);
      }}
    />
  );
  const timesTitle = date && t("timesFor", { date: formatDate(date, locale) });

  return (
    <div className="grid grid-cols-1 gap-6 md:grid-cols-[minmax(0,1fr)_minmax(0,1fr)] md:gap-8">
      <div className="flex flex-col gap-4">
        <div
          aria-busy={days.isPending}
          className="rounded-3xl bg-card p-2 shadow-card sm:p-5"
        >
          <Calendar
            mode="single"
            dir={directionOf(locale)}
            locale={locale === "ar" ? arEG : enGB}
            numerals="latn"
            weekStartsOn={locale === "ar" ? 6 : 1}
            aria-label={t("calendarLabel")}
            labels={{
              labelPrevious: () => t("previousMonth"),
              labelNext: () => t("nextMonth"),
            }}
            month={month}
            onMonthChange={setMonth}
            startMonth={toCalendarDate(today)}
            endMonth={toCalendarDate(lastDay)}
            today={toCalendarDate(today)}
            showOutsideDays={false}
            selected={date ? toCalendarDate(date) : undefined}
            disabled={(day) => !open.has(fromCalendarDate(day))}
            onDayClick={(day, modifiers) => {
              if (modifiers.disabled) return;
              onDateChange(fromCalendarDate(day));
              setSheetOpen(true);
            }}
            className="w-full bg-transparent p-0 [--cell-size:--spacing(9)] [&_.rdp-button\_next]:size-11 [&_.rdp-button\_previous]:size-11 [&_.rdp-month\_caption]:h-11 [&_button:disabled]:opacity-100"
            classNames={{ root: "w-full" }}
          />
        </div>

        {days.isError && (
          <div className="flex flex-col items-start gap-3">
            <p>{t("loadFailed")}</p>
            <Button variant="outline" onClick={() => days.refetch()}>
              {tCommon("retry")}
            </Button>
          </div>
        )}
        {days.data?.length === 0 && (
          <div className="flex flex-col items-start gap-3">
            <p>{t("noDays")}</p>
            {hasNextMonth && (
              <Button
                variant="outline"
                onClick={() =>
                  setMonth(
                    new Date(month.getFullYear(), month.getMonth() + 1, 1),
                  )
                }
              >
                {t("showNextMonth")}
              </Button>
            )}
          </div>
        )}
        {timesTitle && (
          <Button
            variant="outline"
            className="bg-card md:hidden"
            onClick={() => setSheetOpen(true)}
          >
            {timesTitle}
          </Button>
        )}
        <p className="text-sm text-muted-foreground">
          {t("zone", {
            zone: formatZone(business.timeZoneId, locale),
          })}
        </p>
      </div>

      {isWide ? (
        <div>
          <h3 className="mb-4 text-lg font-semibold">
            {timesTitle ?? t("pickDay")}
          </h3>
          {times}
        </div>
      ) : (
        <Sheet open={sheetOpen && date !== null} onOpenChange={setSheetOpen}>
          <SheetContent
            side="bottom"
            showCloseButton={false}
            className="max-h-[80dvh] gap-0 rounded-t-3xl"
          >
            <SheetHeader className="flex-row items-center justify-between border-b py-3">
              <SheetTitle>{timesTitle}</SheetTitle>
              <SheetDescription className="sr-only">
                {t("zone", {
                  zone: formatZone(business.timeZoneId, locale),
                })}
              </SheetDescription>
              <Button variant="ghost" onClick={() => setSheetOpen(false)}>
                {tCommon("close")}
              </Button>
            </SheetHeader>
            <div className="overflow-y-auto overscroll-contain p-4 pb-8">
              {times}
            </div>
          </SheetContent>
        </Sheet>
      )}
    </div>
  );
}
