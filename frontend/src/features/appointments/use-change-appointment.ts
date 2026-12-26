"use client";

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { toast } from "sonner";
import {
  appointmentKey,
  appointmentsKey,
  changeAppointment,
  refreshSchedule,
  type AppointmentAction,
  type AppointmentStatus,
  type OwnerAppointment,
} from "@/lib/api/appointments";
import { ApiError } from "@/lib/api/errors";

const RESULT: Record<AppointmentAction, AppointmentStatus> = {
  cancel: "CancelledByOwner",
  complete: "Completed",
  "no-show": "NoShow",
};

/** The appointment was no longer what the screen showed: changed in another tab, or by the customer. */
export const isOutdated = (error: unknown) =>
  error instanceof ApiError &&
  ["concurrency_conflict", "invalid_status_transition"].includes(error.code);

/** Shows the new status at once and puts the old one back when the API refuses. */
export function useChangeAppointment() {
  const t = useTranslations("owner.schedule.sheet.done");
  const queryClient = useQueryClient();

  const replace = (id: string, change: Partial<OwnerAppointment>) => {
    queryClient.setQueriesData<OwnerAppointment[]>(
      { queryKey: appointmentsKey },
      (items) =>
        items?.map((item) => (item.id === id ? { ...item, ...change } : item)),
    );
    queryClient.setQueryData<OwnerAppointment>(
      appointmentKey(id),
      (item) => item && { ...item, ...change },
    );
  };

  return useMutation({
    mutationFn: changeAppointment,
    networkMode: "always",
    onMutate: async ({ id, action, reason }) => {
      await queryClient.cancelQueries({ queryKey: appointmentsKey });
      await queryClient.cancelQueries({ queryKey: appointmentKey(id) });
      const lists = queryClient.getQueriesData<OwnerAppointment[]>({
        queryKey: appointmentsKey,
      });
      const detail = queryClient.getQueryData<OwnerAppointment>(
        appointmentKey(id),
      );
      replace(id, {
        status: RESULT[action],
        ...(action === "cancel" && { cancellationReason: reason || null }),
      });
      return { lists, detail };
    },
    onSuccess: (saved, { action }) => {
      replace(saved.id, saved);
      toast.success(t(action, { name: saved.customer.name }));
    },
    onError: (_, { id }, before) => {
      before?.lists.forEach(([key, items]) =>
        queryClient.setQueryData(key, items),
      );
      if (before?.detail) {
        queryClient.setQueryData(appointmentKey(id), before.detail);
      }
    },
    onSettled: () => refreshSchedule(queryClient),
  });
}
