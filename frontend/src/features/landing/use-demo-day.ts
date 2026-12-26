"use client";

import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { businessQuery, daysQuery, slotsQuery } from "@/lib/api/public";
import { addDays, localDateOf } from "@/lib/format";

const DAYS_SHOWN = 4;

/** The demo salon's next days and free times, read live, for its first service and the first person who offers it. */
export function useDemoDay(slug: string) {
  const [pickedDate, setDate] = useState<string | null>(null);

  const business = useQuery(businessQuery(slug));
  const zone = business.data?.timeZoneId ?? "UTC";
  const service = business.data?.services[0];
  const staff = business.data?.staff.find((person) =>
    person.serviceIds.includes(service?.id ?? ""),
  );
  const scope = {
    slug,
    serviceId: service?.id ?? "",
    staffId: staff?.id ?? null,
  };

  const today = localDateOf(new Date(), zone);
  const days = useQuery({
    ...daysQuery(scope, today, addDays(today, 13)),
    enabled: !!staff,
  });
  const dates = days.data?.slice(0, DAYS_SHOWN) ?? [];
  // Today is often nearly over, so the page opens on the next full day.
  const date = pickedDate ?? dates[1] ?? dates[0] ?? null;
  const slots = useQuery(slotsQuery(scope, date));

  return {
    business: business.data,
    service,
    staff,
    zone,
    dates,
    date,
    setDate,
    slots: slots.data,
    isEmpty: days.isSuccess && dates.length === 0,
    isFailed:
      business.isError ||
      days.isError ||
      slots.isError ||
      (business.isSuccess && !staff),
  };
}
