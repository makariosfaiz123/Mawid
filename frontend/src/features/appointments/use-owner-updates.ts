"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { toast } from "sonner";
import { useHub } from "@/hooks/use-hub";
import { useRouter } from "@/i18n/navigation";
import {
  appointmentQuery,
  refreshSchedule,
  type AppointmentStatus,
} from "@/lib/api/appointments";
import { formatClock, formatDate } from "@/lib/format";
import { hubToken } from "@/lib/session/client";

const EVENTS = [
  "AppointmentCreated",
  "AppointmentUpdated",
  "AppointmentCancelled",
] as const;
const TOAST_MS = 10_000;

type Payload = { id: string; status: AppointmentStatus };

/** Keeps every dashboard page current, and says so when a customer books or cancels. The owner's own changes are quiet. */
export function useOwnerUpdates() {
  const t = useTranslations("owner.schedule.live");
  const locale = useLocale();
  const router = useRouter();
  const queryClient = useQueryClient();

  async function announce(event: string, { id, status }: Payload) {
    const isNew = event === "AppointmentCreated";
    if (!isNew && status !== "CancelledByCustomer") return;
    const appointment = await queryClient.fetchQuery(appointmentQuery(id));
    if (isNew && appointment.source !== "Online") return;

    const { customer, service, localDate, localStartTime } = appointment;
    toast(t(isNew ? "new" : "cancelled", { name: customer.name }), {
      // The same event twice, such as after a reconnect, replaces its own message.
      id: `${event}-${id}`,
      duration: TOAST_MS,
      description: t("details", {
        service: service.name,
        date: formatDate(localDate, locale),
        time: formatClock(localStartTime.slice(0, 5), locale),
      }),
      action: {
        label: t("show"),
        onClick: () =>
          router.push(`/dashboard/appointments?date=${localDate}&open=${id}`),
      },
    });
  }

  useHub(
    "/hubs/owner",
    EVENTS,
    async (event, payload) => {
      await refreshSchedule(queryClient);
      if (event !== "reconnected") await announce(event, payload as Payload);
    },
    hubToken,
  );
}
