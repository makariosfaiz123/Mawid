"use client";

import { useLocale, useTranslations } from "next-intl";
import { formatNumber } from "@/lib/format";

const HOUR = 60;
const DAY = 24 * HOUR;

/** "45 minutes", "4 hours" or "3 days", in the largest unit that needs no fraction. One day stays "24 hours". */
export function useDuration() {
  const t = useTranslations("common");
  const locale = useLocale();
  return (minutes: number | string) => {
    const total = Number(minutes);
    const [unit, size] =
      total >= 2 * DAY && total % DAY === 0
        ? (["days", DAY] as const)
        : total >= HOUR && total % HOUR === 0
          ? (["hours", HOUR] as const)
          : (["minutes", 1] as const);
    const count = total / size;
    return t(unit, {
      count,
      value: formatNumber(count, locale),
    });
  };
}
