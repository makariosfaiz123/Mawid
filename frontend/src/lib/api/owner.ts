import { queryOptions } from "@tanstack/react-query";
import { complete, ownerClient } from "@/lib/session/client";
import { unwrap, type Schemas } from "./client";

export type Me = Schemas["MeResponse"];
export type OwnerBusiness = Schemas["BusinessDto"];
export type BusinessInput = Schemas["UpdateBusinessRequest"];
export type OwnerService = Schemas["ServiceDto"];
export type ServiceInput = Omit<Schemas["UpsertServiceRequest"], "sortOrder">;
export type OwnerStaff = Schemas["StaffDto"];
export type StaffInput = Omit<Schemas["UpsertStaffRequest"], "sortOrder">;
export type WorkingInterval = { dayOfWeek: number; start: string; end: string };
export type TimeOff = Schemas["TimeOffDto"];
export type TimeOffInput = Schemas["CreateTimeOffRequest"];

export const meQuery = queryOptions({
  queryKey: ["owner", "me"],
  queryFn: ({ signal }) =>
    unwrap(ownerClient.GET("/api/v1/auth/me", { signal })),
});

export const businessQuery = queryOptions({
  queryKey: ["owner", "business"],
  queryFn: ({ signal }) =>
    unwrap(ownerClient.GET("/api/v1/owner/business", { signal })),
});

export const createBusiness = (
  body: Pick<
    Schemas["CreateBusinessRequest"],
    "name" | "slug" | "phone" | "address"
  >,
) =>
  unwrap(
    ownerClient.POST("/api/v1/owner/business", {
      body: { description: null, timeZoneId: null, ...body },
    }),
  );

export const updateBusiness = (body: BusinessInput) =>
  unwrap(ownerClient.PUT("/api/v1/owner/business", { body }));

/** Archived items are included; the pages decide where to show them. */
export const servicesQuery = queryOptions({
  queryKey: ["owner", "services"],
  queryFn: ({ signal }) =>
    unwrap(ownerClient.GET("/api/v1/owner/services", { signal })),
});

/** Leaving out `sortOrder` keeps the item where it is. */
export const saveService = ({
  id,
  ...input
}: ServiceInput & { id: string | null }) => {
  const body = { ...input, sortOrder: null };
  return id
    ? unwrap(
        ownerClient.PUT("/api/v1/owner/services/{id}", {
          params: { path: { id } },
          body,
        }),
      )
    : unwrap(ownerClient.POST("/api/v1/owner/services", { body }));
};

export const archiveService = (id: string) =>
  complete(
    ownerClient.DELETE("/api/v1/owner/services/{id}", {
      params: { path: { id } },
    }),
  );

export const staffQuery = queryOptions({
  queryKey: ["owner", "staff"],
  queryFn: ({ signal }) =>
    unwrap(ownerClient.GET("/api/v1/owner/staff", { signal })),
});

export const saveStaff = ({
  id,
  ...input
}: StaffInput & { id: string | null }) => {
  const body = { ...input, sortOrder: null };
  return id
    ? unwrap(
        ownerClient.PUT("/api/v1/owner/staff/{id}", {
          params: { path: { id } },
          body,
        }),
      )
    : unwrap(ownerClient.POST("/api/v1/owner/staff", { body }));
};

export const archiveStaff = (id: string) =>
  complete(
    ownerClient.DELETE("/api/v1/owner/staff/{id}", {
      params: { path: { id } },
    }),
  );

export const setStaffServices = (id: string, serviceIds: string[]) =>
  unwrap(
    ownerClient.PUT("/api/v1/owner/staff/{id}/services", {
      params: { path: { id } },
      body: { serviceIds },
    }),
  );

const toIntervals = (hours: Schemas["WorkingHoursDto"]): WorkingInterval[] =>
  hours.intervals.map(({ dayOfWeek, start, end }) => ({
    dayOfWeek: Number(dayOfWeek),
    start: start ?? "",
    end: end ?? "",
  }));

export const hoursQuery = (staffId: string) =>
  queryOptions({
    queryKey: ["owner", "hours", staffId],
    queryFn: async ({ signal }) =>
      toIntervals(
        await unwrap(
          ownerClient.GET("/api/v1/owner/staff/{id}/working-hours", {
            params: { path: { id: staffId } },
            signal,
          }),
        ),
      ),
  });

export const saveHours = async (
  staffId: string,
  intervals: WorkingInterval[],
) =>
  toIntervals(
    await unwrap(
      ownerClient.PUT("/api/v1/owner/staff/{id}/working-hours", {
        params: { path: { id: staffId } },
        body: { intervals },
      }),
    ),
  );

export const timeOffQuery = (staffId: string) =>
  queryOptions({
    queryKey: ["owner", "time-off", staffId],
    queryFn: ({ signal }) =>
      unwrap(
        ownerClient.GET("/api/v1/owner/staff/{id}/time-off", {
          params: { path: { id: staffId } },
          signal,
        }),
      ),
  });

export const addTimeOff = (staffId: string, body: TimeOffInput) =>
  unwrap(
    ownerClient.POST("/api/v1/owner/staff/{id}/time-off", {
      params: { path: { id: staffId } },
      body,
    }),
  );

export const deleteTimeOff = (id: string) =>
  complete(
    ownerClient.DELETE("/api/v1/owner/time-off/{id}", {
      params: { path: { id } },
    }),
  );
