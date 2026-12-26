"use client";

import { CalendarPlusIcon, CheckIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef } from "react";
import { DetailsList } from "@/components/details-list";
import { Button } from "@/components/ui/button";
import { Link } from "@/i18n/navigation";
import type { Booking, Business } from "@/lib/api/public";
import { formatDate, formatPrice, formatTime, localDateOf } from "@/lib/format";
import { createIcs } from "@/lib/ics";

function download(fileName: string, content: string) {
  const url = URL.createObjectURL(
    new Blob([content], { type: "text/calendar;charset=utf-8" }),
  );
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function BookingDone({
  business,
  booking,
  onRestart,
}: {
  business: Business;
  booking: Booking;
  onRestart: () => void;
}) {
  const t = useTranslations("booking.done");
  const tSummary = useTranslations("booking.summary");
  const locale = useLocale();
  const heading = useRef<HTMLHeadingElement>(null);
  const zone = business.timeZoneId;

  useEffect(() => {
    heading.current?.focus();
    window.scrollTo({ top: 0 });
  }, []);

  return (
    <div className="mx-auto flex w-full max-w-xl settle flex-col gap-6">
      <div className="flex flex-col items-center gap-3 text-center">
        <div
          aria-hidden
          className="shop-sky relative mb-2 h-36 w-full overflow-clip rounded-3xl"
        >
          <span className="done-sun">
            <CheckIcon strokeWidth={3} className="size-9" />
          </span>
          <span className="absolute inset-x-0 bottom-0 h-8 bg-[#35a37e]" />
        </div>
        <h2
          ref={heading}
          tabIndex={-1}
          className="text-3xl font-bold outline-none"
        >
          {t("title")}
        </h2>
        {booking.customer.email && (
          <p className="text-muted-foreground">
            {t.rich("text", {
              email: () => (
                <bdi className="font-medium wrap-anywhere text-foreground">
                  {booking.customer.email}
                </bdi>
              ),
            })}
          </p>
        )}
      </div>

      <div className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
        <DetailsList
          rows={[
            {
              key: "service",
              label: tSummary("service"),
              value: <bdi>{booking.service.name}</bdi>,
            },
            {
              key: "staff",
              label: tSummary("staff"),
              value: <bdi>{booking.staff.name}</bdi>,
            },
            {
              key: "date",
              label: tSummary("date"),
              value: formatDate(localDateOf(booking.startUtc, zone), locale),
            },
            {
              key: "time",
              label: tSummary("time"),
              value: formatTime(booking.startUtc, zone, locale),
            },
            {
              key: "price",
              label: tSummary("price"),
              value: formatPrice(booking.service.price, locale),
            },
          ]}
        />
      </div>

      <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:justify-center">
        <Button
          size="lg"
          onClick={() =>
            download(
              "mawid.ics",
              createIcs({
                id: booking.id,
                title: t("eventTitle", {
                  service: booking.service.name,
                  business: business.name,
                }),
                startUtc: booking.startUtc,
                endUtc: booking.endUtc,
                location: business.address,
              }),
            )
          }
        >
          <CalendarPlusIcon data-icon="inline-start" />
          {t("addToCalendar")}
        </Button>
        <Button asChild size="lg" variant="outline" className="bg-card">
          <Link
            href={`/b/${business.slug}/manage/${booking.id}#token=${encodeURIComponent(booking.manageToken)}`}
          >
            {t("manage")}
          </Link>
        </Button>
        <Button size="lg" variant="ghost" onClick={onRestart}>
          {t("another")}
        </Button>
      </div>
    </div>
  );
}
