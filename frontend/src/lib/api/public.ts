import { keepPreviousData, queryOptions } from "@tanstack/react-query";
import { apiClient, unwrap, type Schemas } from "./client";

export type Business = Schemas["PublicBusinessDto"];
export type Service = Schemas["PublicServiceDto"];
export type Staff = Schemas["PublicStaffDto"];
export type Slot = Schemas["SlotDto"];
export type Booking = Schemas["BookingResponse"];
export type Appointment = Schemas["PublicAppointmentDto"];
export type CreateBooking = Schemas["CreateAppointmentRequest"];

/** What the visitor is looking at. A null `staffId` means any available person. */
export type AvailabilityScope = {
  slug: string;
  serviceId: string;
  staffId: string | null;
};

export const businessQuery = (slug: string) =>
  queryOptions({
    queryKey: ["business", slug],
    queryFn: ({ signal }) =>
      unwrap(
        apiClient.GET("/api/v1/public/businesses/{slug}", {
          params: { path: { slug } },
          signal,
        }),
      ),
  });

/** Matches every availability query of a business, for refreshing after a change. */
export const availabilityKey = (slug: string) => ["availability", slug];

export const daysQuery = (
  { slug, serviceId, staffId }: AvailabilityScope,
  from: string,
  to: string,
) =>
  queryOptions({
    queryKey: [
      ...availabilityKey(slug),
      "days",
      { serviceId, staffId, from, to },
    ],
    queryFn: async ({ signal }) => {
      const { days } = await unwrap(
        apiClient.GET("/api/v1/public/businesses/{slug}/availability/days", {
          params: {
            path: { slug },
            query: {
              serviceId,
              staffId: staffId ?? undefined,
              from,
              to,
            },
          },
          signal,
        }),
      );
      return days.map((day) => day.date);
    },
    enabled: serviceId !== "",
  });

export const slotsQuery = (
  { slug, serviceId, staffId }: AvailabilityScope,
  date: string | null,
) =>
  queryOptions({
    queryKey: [...availabilityKey(slug), "slots", { serviceId, staffId, date }],
    queryFn: async ({ signal }) => {
      const { slots } = await unwrap(
        apiClient.GET("/api/v1/public/businesses/{slug}/availability/slots", {
          params: {
            path: { slug },
            query: {
              serviceId,
              staffId: staffId ?? undefined,
              date: date ?? undefined,
            },
          },
          signal,
        }),
      );
      return slots;
    },
    enabled: serviceId !== "" && date !== null,
  });

export const createBooking = (
  slug: string,
  body: CreateBooking,
  idempotencyKey: string,
): Promise<Booking> =>
  unwrap(
    apiClient.POST("/api/v1/public/businesses/{slug}/appointments", {
      params: {
        path: { slug },
        header: { "Idempotency-Key": idempotencyKey },
      },
      body,
    }),
  );

export const appointmentQuery = (id: string, token: string) =>
  queryOptions({
    queryKey: ["appointment", id, token],
    queryFn: ({ signal }) =>
      unwrap(
        apiClient.GET("/api/v1/public/appointments/{id}", {
          params: {
            path: { id },
            header: { "X-Manage-Token": token },
          },
          signal,
        }),
      ),
    enabled: token !== "",
    placeholderData: keepPreviousData,
  });

export const cancelAppointment = (
  id: string,
  token: string,
): Promise<Appointment> =>
  unwrap(
    apiClient.POST("/api/v1/public/appointments/{id}/cancel", {
      params: { path: { id }, header: { "X-Manage-Token": token } },
    }),
  );
