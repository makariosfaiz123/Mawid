import type { Locale } from "@/i18n/routing";

/**
 * All dates and times are shown in the business time zone, never the visitor's. Arabic uses Western digits so that
 * times, prices and phone numbers read the same way everywhere.
 */
const INTL_LOCALE: Record<Locale, string> = {
  ar: "ar-EG-u-nu-latn",
  en: "en-GB",
};

const cache = new Map<string, Intl.DateTimeFormat>();

function dateFormat(locale: string, options: Intl.DateTimeFormatOptions) {
  const key = locale + JSON.stringify(options);
  let format = cache.get(key);
  if (!format) {
    format = new Intl.DateTimeFormat(locale, options);
    cache.set(key, format);
  }
  return format;
}

export function formatTime(instant: string, timeZone: string, locale: Locale) {
  return dateFormat(INTL_LOCALE[locale], {
    hour: "numeric",
    minute: "2-digit",
    hour12: true,
    timeZone,
  })
    .format(new Date(instant))
    .replace(/\s/g, "\u00a0"); // "10:45 am" never breaks across two lines
}

/** Formats a calendar date such as `2026-12-28`, which has no time zone of its own. */
export function formatDate(
  localDate: string,
  locale: Locale,
  style: "long" | "short" = "long",
) {
  return dateFormat(INTL_LOCALE[locale], {
    weekday: style,
    day: "numeric",
    month: style,
    timeZone: "UTC",
  }).format(new Date(`${localDate}T00:00:00Z`));
}

export function formatNumber(value: number, locale: Locale) {
  return new Intl.NumberFormat(INTL_LOCALE[locale]).format(value);
}

export function formatPrice(amount: number | string, locale: Locale) {
  return new Intl.NumberFormat(INTL_LOCALE[locale], {
    style: "currency",
    currency: "EGP",
    trailingZeroDisplay: "stripIfInteger",
  }).format(Number(amount));
}

/** A name people recognise, such as "Egypt Time". British English would only give "EET". */
export function formatZone(timeZone: string, locale: Locale) {
  const parts = dateFormat(locale === "en" ? "en-US" : INTL_LOCALE[locale], {
    timeZone,
    timeZoneName: "shortGeneric",
  }).formatToParts(new Date());
  return parts.find((part) => part.type === "timeZoneName")?.value ?? timeZone;
}

/** The calendar date (`yyyy-MM-dd`) of an instant in a time zone. */
export function localDateOf(instant: Date | string, timeZone: string) {
  return dateFormat("en-CA", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    timeZone,
  }).format(new Date(instant));
}

/** The time of day (`HH:mm`) of an instant in a time zone. */
export function localTimeOf(instant: Date | string, timeZone: string) {
  return dateFormat("en-GB", {
    hour: "2-digit",
    minute: "2-digit",
    hourCycle: "h23",
    timeZone,
  }).format(new Date(instant));
}

export function addDays(localDate: string, days: number) {
  const date = new Date(`${localDate}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

/** Calendar widgets work with browser-local `Date`s; these two only carry year, month and day across. */
export function toCalendarDate(localDate: string) {
  const [year, month, day] = localDate.split("-").map(Number);
  return new Date(year, month - 1, day);
}

export function fromCalendarDate(date: Date) {
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** Weekday name and day number apart, for day buttons. */
export function formatDateParts(localDate: string, locale: Locale) {
  const date = new Date(`${localDate}T00:00:00Z`);
  const format = (options: Intl.DateTimeFormatOptions) =>
    dateFormat(INTL_LOCALE[locale], { ...options, timeZone: "UTC" }).format(
      date,
    );
  return {
    weekday: format({ weekday: "short" }),
    initial: format({ weekday: "narrow" }),
    day: format({ day: "numeric" }),
  };
}

/** "December 2026", for the month a date belongs to. */
export const formatMonth = (localDate: string, locale: Locale) =>
  dateFormat(INTL_LOCALE[locale], {
    month: "long",
    year: "numeric",
    timeZone: "UTC",
  }).format(new Date(`${localDate}T00:00:00Z`));

/** The name of a weekday, 0 being Sunday. 2023-01-01 was one. */
export const formatWeekday = (dayOfWeek: number, locale: Locale) =>
  dateFormat(INTL_LOCALE[locale], { weekday: "long", timeZone: "UTC" }).format(
    new Date(Date.UTC(2023, 0, 1 + dayOfWeek)),
  );

/** A time of day such as "17:30", which belongs to no particular date. */
export const formatClock = (time: string, locale: Locale) =>
  formatTime(`2023-01-01T${time}:00Z`, "UTC", locale);

/** "28 December 2026", or both ends when they differ. */
export function formatDateRange(from: string, to: string, locale: Locale) {
  return dateFormat(INTL_LOCALE[locale], {
    day: "numeric",
    month: "long",
    year: "numeric",
    timeZone: "UTC",
  }).formatRange(new Date(`${from}T00:00:00Z`), new Date(`${to}T00:00:00Z`));
}
