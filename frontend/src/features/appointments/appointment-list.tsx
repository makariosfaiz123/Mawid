"use client";

import { ChevronLeftIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Fragment } from "react";
import { isCancelled, type OwnerAppointment } from "@/lib/api/appointments";
import { formatTime } from "@/lib/format";
import { cn } from "@/lib/utils";
import { STATUS_COLOURS, StatusBadge } from "./status";

/** Appointments one under the other. The line of the current time sits between the ones before and after it. */
export function AppointmentList({
  items,
  timeZone,
  now,
  onOpen,
}: {
  items: readonly OwnerAppointment[];
  timeZone: string;
  /** Only for the list of today. */
  now?: Date;
  onOpen: (id: string) => void;
}) {
  const t = useTranslations("owner.schedule");
  const locale = useLocale();
  const nowIndex = now
    ? items.findIndex((item) => Date.parse(item.startUtc) > now.getTime())
    : -1;

  return (
    <ul className="flex flex-col gap-2.5">
      {items.map((item, index) => (
        <Fragment key={item.id}>
          {now && index === nowIndex && (
            <li className="flex items-center gap-2 text-sm font-semibold">
              <span aria-hidden className="size-2.5 rounded-full bg-coral" />
              {t("now", {
                time: formatTime(now.toISOString(), timeZone, locale),
              })}
              <span aria-hidden className="h-0.5 flex-1 bg-coral" />
            </li>
          )}
          <li>
            <button
              type="button"
              onClick={() => onOpen(item.id)}
              className="flex min-h-20 w-full items-center gap-3 rounded-2xl bg-card px-4 py-3 text-start shadow-card transition-[translate] duration-200 outline-none hover:-translate-y-0.5 focus-visible:ring-3 focus-visible:ring-ring/50 sm:gap-4 sm:px-5"
            >
              <span className="w-18 shrink-0 tabular-nums">
                <span className="block font-heading font-bold">
                  {formatTime(item.startUtc, timeZone, locale)}
                </span>
                <span className="block text-sm text-muted-foreground">
                  {formatTime(item.endUtc, timeZone, locale)}
                </span>
              </span>
              <span
                aria-hidden
                className={cn(
                  "w-1.5 shrink-0 self-stretch rounded-full",
                  STATUS_COLOURS[item.status],
                  item.status === "Confirmed" && "bg-primary dark:bg-primary",
                )}
              />
              <span className="min-w-0 flex-1">
                <span
                  className={cn(
                    "block font-semibold wrap-anywhere",
                    isCancelled(item.status) && "line-through",
                  )}
                >
                  <bdi>{item.customer.name}</bdi>
                </span>
                <span className="block text-sm wrap-anywhere text-muted-foreground">
                  {t.rich("with", {
                    service: () => <bdi>{item.service.name}</bdi>,
                    staff: () => <bdi>{item.staff.name}</bdi>,
                  })}
                </span>
                {item.status !== "Confirmed" && (
                  <StatusBadge status={item.status} className="mt-1.5" />
                )}
              </span>
              <ChevronLeftIcon
                aria-hidden
                className="size-5 shrink-0 text-muted-foreground ltr:-scale-x-100"
              />
            </button>
          </li>
        </Fragment>
      ))}
    </ul>
  );
}
