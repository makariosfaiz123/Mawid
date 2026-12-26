"use client";

import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CheckIcon, PhoneIcon, UserXIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { DetailsList, type DetailRow } from "@/components/details-list";
import { FormAlert } from "@/components/form-alert";
import { AreaField } from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { Skeleton } from "@/components/ui/skeleton";
import { useDuration } from "@/hooks/use-duration";
import { useErrorMessage } from "@/hooks/use-error-message";
import { useMediaQuery } from "@/hooks/use-media-query";
import {
  appointmentQuery,
  appointmentsKey,
  type AppointmentAction,
  type OwnerAppointment,
} from "@/lib/api/appointments";
import { ApiError } from "@/lib/api/errors";
import { formatDate, formatPrice, formatTime } from "@/lib/format";
import { StatusBadge } from "./status";
import { isOutdated, useChangeAppointment } from "./use-change-appointment";

const MAX_REASON = 300;

function Actions({
  appointment,
  now,
}: {
  appointment: OwnerAppointment;
  now: Date;
}) {
  const t = useTranslations("owner.schedule.sheet");
  const errorMessage = useErrorMessage();
  const change = useChangeAppointment();
  const [isCancelling, setIsCancelling] = useState(false);
  const [reason, setReason] = useState("");

  const send = (action: AppointmentAction) =>
    change.mutate(
      {
        id: appointment.id,
        rowVersion: appointment.rowVersion,
        action,
        reason: reason.trim() || null,
      },
      { onSettled: () => setIsCancelling(false) },
    );
  const alert = change.isError && (
    <FormAlert>
      {isOutdated(change.error) ? t("changed") : errorMessage(change.error)}
    </FormAlert>
  );

  if (appointment.status !== "Confirmed") return alert || null;

  if (Date.parse(appointment.startUtc) <= now.getTime()) {
    return (
      <div className="flex flex-col gap-3">
        {alert}
        <div className="grid grid-cols-1 gap-3 min-[22rem]:grid-cols-2">
          <Button
            size="lg"
            variant="sun"
            disabled={change.isPending}
            onClick={() => send("complete")}
          >
            <CheckIcon aria-hidden />
            {t("attended")}
          </Button>
          <Button
            size="lg"
            variant="outline"
            disabled={change.isPending}
            onClick={() => send("no-show")}
          >
            <UserXIcon aria-hidden />
            {t("noShow")}
          </Button>
        </div>
        <p className="text-sm text-muted-foreground">{t("final")}</p>
      </div>
    );
  }

  return isCancelling ? (
    <form
      ref={(form) => {
        form?.scrollIntoView({ block: "nearest" });
        form?.querySelector("h3")?.focus({ preventScroll: true });
      }}
      noValidate
      className="flex flex-col gap-4"
      onSubmit={(event) => {
        event.preventDefault();
        send("cancel");
      }}
    >
      <h3 tabIndex={-1} className="font-heading text-lg font-bold outline-none">
        {t("cancelTitle")}
      </h3>
      <AreaField
        id="cancel-reason"
        label={t("cancelReason")}
        hint={
          appointment.customer.email ? t("cancelEmail") : t("cancelNoEmail")
        }
        maxLength={MAX_REASON}
        value={reason}
        onChange={(event) => setReason(event.target.value)}
      />
      <div className="flex flex-col gap-3">
        <SubmitButton
          size="lg"
          variant="destructive"
          pending={change.isPending}
          pendingLabel={t("pending")}
        >
          {t("confirmCancel")}
        </SubmitButton>
        <Button
          size="lg"
          variant="outline"
          disabled={change.isPending}
          onClick={() => setIsCancelling(false)}
        >
          {t("keep")}
        </Button>
      </div>
    </form>
  ) : (
    <div className="flex flex-col gap-3">
      {alert}
      <Button
        size="lg"
        variant="destructive"
        onClick={() => setIsCancelling(true)}
      >
        {t("cancel")}
      </Button>
      <p className="text-sm text-muted-foreground">{t("whenStarted")}</p>
    </div>
  );
}

function Details({
  appointment,
  timeZone,
}: {
  appointment: OwnerAppointment;
  timeZone: string;
}) {
  const t = useTranslations("owner.schedule.sheet");
  const tSummary = useTranslations("booking.summary");
  const tTime = useTranslations("booking.time");
  const locale = useLocale();
  const duration = useDuration();
  const { customer, service, staff } = appointment;

  const rows: DetailRow[] = [
    {
      key: "time",
      label: tSummary("time"),
      value: tTime("chosen", {
        date: formatDate(appointment.localDate, locale),
        time: formatTime(appointment.startUtc, timeZone, locale),
      }),
    },
    {
      key: "service",
      label: tSummary("service"),
      value: <bdi>{service.name}</bdi>,
    },
    {
      key: "staff",
      label: tSummary("staff"),
      value: <bdi>{staff.name}</bdi>,
    },
    {
      key: "duration",
      label: tSummary("duration"),
      value: duration(service.durationMinutes),
    },
    ...(appointment.price === null
      ? []
      : [
          {
            key: "price",
            label: tSummary("price"),
            value: formatPrice(appointment.price, locale),
          },
        ]),
    {
      key: "phone",
      label: tSummary("phone"),
      value: <bdi dir="ltr">{customer.phone}</bdi>,
    },
    ...(customer.email
      ? [
          {
            key: "email",
            label: tSummary("email"),
            value: <bdi dir="ltr">{customer.email}</bdi>,
          },
        ]
      : []),
    ...(appointment.notes
      ? [
          {
            key: "notes",
            label: tSummary("notes"),
            value: <bdi>{appointment.notes}</bdi>,
          },
        ]
      : []),
    {
      key: "source",
      label: t("source"),
      value: t(`sources.${appointment.source}`),
    },
    ...(appointment.cancellationReason
      ? [
          {
            key: "reason",
            label: t("reason"),
            value: <bdi>{appointment.cancellationReason}</bdi>,
          },
        ]
      : []),
  ];

  return (
    <>
      <div className="flex gap-3">
        <Button asChild variant="secondary" className="flex-1">
          <a href={`tel:${customer.phone}`}>
            <PhoneIcon aria-hidden />
            {t("call")}
          </a>
        </Button>
        <Button asChild variant="secondary" className="flex-1">
          <a
            href={`https://wa.me/${customer.phone.replace("+", "")}`}
            target="_blank"
            rel="noreferrer"
          >
            {t("whatsapp")}
          </a>
        </Button>
      </div>
      <DetailsList rows={rows} />
    </>
  );
}

/** One appointment with everything the owner can do to it. */
export function AppointmentSheet({
  id,
  timeZone,
  now,
  onClose,
}: {
  id: string | null;
  timeZone: string;
  now: Date;
  onClose: () => void;
}) {
  const t = useTranslations("owner.schedule.sheet");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const isWide = useMediaQuery("(min-width: 48rem)");
  const queryClient = useQueryClient();
  // The words stay until the panel is gone.
  const [shownId, setShownId] = useState(id);
  if (id && id !== shownId) setShownId(id);

  const query = useQuery({
    ...appointmentQuery(shownId ?? ""),
    enabled: id !== null,
    // The lists already hold it, so it opens without waiting.
    placeholderData: () =>
      queryClient
        .getQueriesData<OwnerAppointment[]>({ queryKey: appointmentsKey })
        .flatMap(([, items]) => items ?? [])
        .find((item) => item.id === shownId),
  });
  const appointment = query.data;
  const isMissing =
    query.error instanceof ApiError && [400, 404].includes(query.error.status);

  return (
    <Sheet open={id !== null} onOpenChange={(open) => !open && onClose()}>
      <SheetContent
        side={!isWide ? "bottom" : locale === "ar" ? "left" : "right"}
        showCloseButton={false}
        className="gap-0 text-base max-md:max-h-[88dvh] max-md:rounded-t-3xl md:data-[side=left]:w-md md:data-[side=left]:max-w-md md:data-[side=right]:w-md md:data-[side=right]:max-w-md"
      >
        <SheetHeader className="flex-row items-start justify-between gap-3 border-b px-5 py-4">
          <div className="flex min-w-0 flex-col gap-2">
            <SheetTitle className="text-2xl font-bold wrap-anywhere">
              {appointment ? (
                <bdi>{appointment.customer.name}</bdi>
              ) : isMissing ? (
                t("missing")
              ) : (
                t("loading")
              )}
            </SheetTitle>
            {appointment && <StatusBadge status={appointment.status} />}
            <SheetDescription className="sr-only">
              {appointment?.service.name}
            </SheetDescription>
          </div>
          <Button variant="ghost" className="-me-2" onClick={onClose}>
            {tCommon("close")}
          </Button>
        </SheetHeader>
        <div className="flex flex-col gap-6 overflow-y-auto overscroll-contain p-5 pb-8">
          {appointment ? (
            <>
              <Details appointment={appointment} timeZone={timeZone} />
              <Actions
                key={appointment.id}
                appointment={appointment}
                now={now}
              />
            </>
          ) : query.isError ? (
            !isMissing && (
              <LoadFailed error={query.error} onRetry={() => query.refetch()} />
            )
          ) : (
            <Skeleton className="h-64 rounded-2xl" />
          )}
        </div>
      </SheetContent>
    </Sheet>
  );
}
