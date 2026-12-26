"use client";

import { useQueries, useQuery } from "@tanstack/react-query";
import { hoursQuery, servicesQuery, staffQuery } from "@/lib/api/owner";

/** What a shop still needs before a customer can book: a service, someone who offers it, and that person's hours. */
export function useShopProgress() {
  const services = useQuery(servicesQuery);
  const staff = useQuery(staffQuery);

  const offered = (services.data ?? []).filter((service) => service.isActive);
  const offeredIds = new Set(offered.map((service) => service.id));
  const working = (staff.data ?? []).filter(
    (person) =>
      person.isActive && person.serviceIds.some((id) => offeredIds.has(id)),
  );
  const hours = useQueries({
    queries: working.map((person) => hoursQuery(person.id)),
  });

  const all = [services, staff, ...hours];
  const failed = all.find((query) => query.isError && !query.data);
  const steps = {
    services: offered.length > 0,
    staff: working.length > 0,
    hours: hours.some((query) => !!query.data?.length),
  };

  return {
    steps,
    done: Object.values(steps).filter(Boolean).length,
    services: offered,
    /** The first person who still has no hours, to send the owner straight there. */
    withoutHours: working.find((_, index) => hours[index]?.data?.length === 0),
    isPending: !failed && all.some((query) => query.isPending),
    error: failed?.error,
    retry: () => all.forEach((query) => query.isError && query.refetch()),
  };
}
