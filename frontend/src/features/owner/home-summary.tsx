"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { AppointmentList } from "@/features/appointments/appointment-list";
import { useNow } from "@/hooks/use-now";
import { Link, useRouter } from "@/i18n/navigation";
import {
  appointmentsQuery,
  isCancelled,
  summaryQuery,
  type Summary,
} from "@/lib/api/appointments";
import {
  formatMonth,
  formatNumber,
  formatPrice,
  localDateOf,
} from "@/lib/format";
import { cn } from "@/lib/utils";

const LIST_LENGTH = 4;
const BARS = 4;

const CARD =
  "flex min-w-0 flex-col gap-5 rounded-3xl bg-card p-5 shadow-card sm:p-7";

function Today({ timeZone }: { timeZone: string }) {
  const t = useTranslations("owner.home");
  const locale = useLocale();
  const router = useRouter();
  const now = useNow();
  const today = localDateOf(now, timeZone);
  const query = useQuery(appointmentsQuery(today, today));

  const standing = (query.data ?? []).filter(
    (item) => !isCancelled(item.status),
  );
  const left = standing.filter(
    (item) =>
      item.status === "Confirmed" && Date.parse(item.endUtc) > now.getTime(),
  );
  // The one in the chair comes first, then what is still ahead.
  const shown = left.slice(0, LIST_LENGTH);

  return (
    <section className={CARD}>
      <div>
        <h2 className="text-xl font-bold">{t("todayTitle")}</h2>
        {query.data && (
          <p className="text-muted-foreground">
            {standing.length === 0
              ? t("todayNone")
              : left.length === 0
                ? t("todayDone")
                : t("todayLeft", {
                    count: left.length,
                    value: formatNumber(left.length, locale),
                  })}
          </p>
        )}
      </div>
      {query.data ? (
        shown.length > 0 && (
          <div className="-mx-2 rounded-3xl bg-background p-2">
            <AppointmentList
              items={shown}
              timeZone={timeZone}
              onOpen={(id) => router.push(`/dashboard/appointments?open=${id}`)}
            />
          </div>
        )
      ) : query.isError ? (
        <LoadFailed error={query.error} onRetry={() => query.refetch()} />
      ) : (
        <Skeleton className="h-44 rounded-2xl" />
      )}
      <Button
        asChild
        size="lg"
        variant="outline"
        className="mt-auto self-start"
      >
        <Link href="/dashboard/appointments">{t("openSchedule")}</Link>
      </Button>
    </section>
  );
}

/** In this order neighbours stay apart for colour-blind readers too. */
const PARTS = [
  { key: "Completed", fill: "bg-[#1f8a66] dark:bg-[#35a37e]" },
  { key: "Confirmed", fill: "bg-[#2d57c9] dark:bg-[#6f8df0]" },
  { key: "NoShow", fill: "bg-[#e0603f] dark:bg-[#e2764f]" },
  { key: "cancelled", fill: "bg-[#b9c3d6] dark:bg-[#5a6a92]" },
] as const;

function Bars({
  title,
  items,
}: {
  title: string;
  items: Summary["byService"] | Summary["byStaff"];
}) {
  const t = useTranslations("owner.home.month");
  const locale = useLocale();
  const all = items.map((item) => ({
    id: "serviceId" in item ? item.serviceId : item.staffId,
    name: item.name,
    count: Number(item.count),
  }));
  const rest = all.slice(BARS).reduce((sum, item) => sum + item.count, 0);
  const rows = [
    ...all.slice(0, BARS),
    ...(rest > 0 ? [{ id: "others", name: t("others"), count: rest }] : []),
  ];
  const longest = Math.max(...rows.map((row) => row.count), 1);

  return (
    <div className="min-w-0">
      <h3 className="mb-2 font-semibold">{title}</h3>
      <ul className="flex flex-col gap-2.5">
        {rows.map((row) => (
          <li key={row.id} className="text-sm">
            <span className="flex justify-between gap-3">
              <bdi className="truncate" title={row.name}>
                {row.name}
              </bdi>
              <span className="font-semibold tabular-nums">
                {formatNumber(row.count, locale)}
              </span>
            </span>
            <span
              aria-hidden
              className="mt-1 block h-2 rounded-e bg-primary"
              style={{ width: `${(row.count / longest) * 100}%` }}
            />
          </li>
        ))}
      </ul>
    </div>
  );
}

function Month({ timeZone }: { timeZone: string }) {
  const t = useTranslations("owner.home");
  const locale = useLocale();
  const query = useQuery(summaryQuery);
  const summary = query.data;
  const title = formatMonth(localDateOf(new Date(), timeZone), locale);

  if (!summary) {
    return (
      <section className={CARD}>
        <h2 className="text-xl font-bold">{title}</h2>
        {query.isError ? (
          <LoadFailed error={query.error} onRetry={() => query.refetch()} />
        ) : (
          <Skeleton className="h-60 rounded-2xl" />
        )}
      </section>
    );
  }

  const { totals } = summary;
  const counts = {
    Completed: Number(totals.completed),
    Confirmed: Number(totals.confirmed),
    NoShow: Number(totals.noShow),
    cancelled: Number(totals.cancelled),
  };
  const next7 = Number(summary.next7Days);
  const isEmpty = Object.values(counts).every((count) => count === 0);

  return (
    <section className={CARD}>
      <h2 className="text-xl font-bold">{title}</h2>
      {isEmpty ? (
        <p className="text-muted-foreground">{t("month.none")}</p>
      ) : (
        <>
          <p>
            <span className="block font-heading text-4xl font-bold tabular-nums">
              {formatPrice(summary.revenueCompleted, locale)}
            </span>
            <span className="text-muted-foreground">{t("month.revenue")}</span>
          </p>
          <div>
            <h3 className="mb-2 font-semibold">{t("month.statusTitle")}</h3>
            <div
              aria-hidden
              className="flex h-3 gap-0.5 overflow-hidden rounded"
            >
              {PARTS.filter(({ key }) => counts[key] > 0).map(
                ({ key, fill }) => (
                  <span
                    key={key}
                    className={cn("min-w-1", fill)}
                    style={{ flexGrow: counts[key], flexBasis: 0 }}
                  />
                ),
              )}
            </div>
            <ul className="mt-3 flex flex-wrap gap-x-5 gap-y-1.5 text-sm">
              {PARTS.map(({ key, fill }) => (
                <li key={key} className="flex items-center gap-2">
                  <span aria-hidden className={cn("size-3 rounded-sm", fill)} />
                  {t(`month.${key}`)}
                  <span className="font-semibold tabular-nums">
                    {formatNumber(counts[key], locale)}
                  </span>
                </li>
              ))}
            </ul>
          </div>
          {summary.byService.length > 0 && (
            <div className="grid grid-cols-1 gap-6 min-[26rem]:grid-cols-2">
              <Bars title={t("month.byService")} items={summary.byService} />
              <Bars title={t("month.byStaff")} items={summary.byStaff} />
            </div>
          )}
        </>
      )}
      <p className="mt-auto border-t pt-4 text-sm text-muted-foreground">
        {t("next7", { count: next7, value: formatNumber(next7, locale) })}
      </p>
    </section>
  );
}

/** How today looks and how the month is going, for a shop that takes bookings. */
export function HomeSummary({ timeZone }: { timeZone: string }) {
  return (
    <div className="mb-6 grid grid-cols-1 gap-6 lg:mb-8 lg:grid-cols-2 lg:gap-8">
      <Today timeZone={timeZone} />
      <Month timeZone={timeZone} />
    </div>
  );
}
