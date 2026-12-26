import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { ownerClient } from "@/lib/session/client";
import { unwrap, type Schemas } from "./client";
import type { CreateBooking } from "./public";

export type OwnerAppointment = Schemas["OwnerAppointmentDto"];
export type AppointmentStatus = Schemas["AppointmentStatus"];
export type Summary = Schemas["DashboardSummaryDto"];

const PAGE_SIZE = 100;

export const appointmentsKey = ["owner", "appointments"] as const;
const summaryKey = ["owner", "summary"] as const;
const slotsKey = ["owner", "slots"] as const;
export const appointmentKey = (id: string) =>
  ["owner", "appointment", id] as const;

/** Every appointment between two dates, both included, in order of time. Cancelled ones are part of it. */
export const appointmentsQuery = (from: string, to: string) =>
  queryOptions({
    queryKey: [...appointmentsKey, { from, to }],
    queryFn: async ({ signal }) => {
      const all: OwnerAppointment[] = [];
      for (let page = 1; ; page++) {
        const { items, totalCount } = await unwrap(
          ownerClient.GET("/api/v1/owner/appointments", {
            params: {
              query: { From: from, To: to, Page: page, PageSize: PAGE_SIZE },
            },
            signal,
          }),
        );
        all.push(...items);
        if (items.length === 0 || all.length >= Number(totalCount)) return all;
      }
    },
  });

export const appointmentQuery = (id: string) =>
  queryOptions({
    queryKey: appointmentKey(id),
    queryFn: ({ signal }) =>
      unwrap(
        ownerClient.GET("/api/v1/owner/appointments/{id}", {
          params: { path: { id } },
          signal,
        }),
      ),
  });

/** This month, unless the API is told otherwise. */
export const summaryQuery = queryOptions({
  queryKey: summaryKey,
  queryFn: ({ signal }) =>
    unwrap(ownerClient.GET("/api/v1/owner/dashboard/summary", { signal })),
});

/** Times the owner may book by hand: free and inside working hours, however near or far. */
export const ownerSlotsQuery = (
  serviceId: string,
  staffId: string | null,
  date: string,
) =>
  queryOptions({
    queryKey: [...slotsKey, { serviceId, staffId, date }],
    queryFn: async ({ signal }) => {
      const { slots } = await unwrap(
        ownerClient.GET("/api/v1/owner/appointments/slots", {
          params: { query: { serviceId, staffId: staffId ?? undefined, date } },
          signal,
        }),
      );
      return slots;
    },
    enabled: serviceId !== "" && date !== "",
    staleTime: 0,
  });

export const createManualBooking = (
  body: CreateBooking,
  idempotencyKey: string,
) =>
  unwrap(
    ownerClient.POST("/api/v1/owner/appointments", {
      params: { header: { "Idempotency-Key": idempotencyKey } },
      body,
    }),
  );

export type AppointmentAction = "cancel" | "complete" | "no-show";
export type AppointmentChange = {
  id: string;
  action: AppointmentAction;
  /** The version on the screen. The API refuses the change when someone else was faster. */
  rowVersion: string;
  reason?: string | null;
};

export const changeAppointment = ({
  id,
  action,
  rowVersion,
  reason = null,
}: AppointmentChange) => {
  const params = { path: { id } };
  switch (action) {
    case "cancel":
      return unwrap(
        ownerClient.POST("/api/v1/owner/appointments/{id}/cancel", {
          params,
          body: { reason, rowVersion },
        }),
      );
    case "complete":
      return unwrap(
        ownerClient.POST("/api/v1/owner/appointments/{id}/complete", {
          params,
          body: { rowVersion },
        }),
      );
    case "no-show":
      return unwrap(
        ownerClient.POST("/api/v1/owner/appointments/{id}/no-show", {
          params,
          body: { rowVersion },
        }),
      );
  }
};

/** After anything that changes the schedule: the lists, the open appointment, the numbers and the free times. */
export const refreshSchedule = (queryClient: QueryClient) =>
  Promise.all(
    [appointmentsKey, ["owner", "appointment"], summaryKey, slotsKey].map(
      (queryKey) => queryClient.invalidateQueries({ queryKey }),
    ),
  );

export const isCancelled = (status: AppointmentStatus) =>
  status === "CancelledByCustomer" || status === "CancelledByOwner";
