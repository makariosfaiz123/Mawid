"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef, useState } from "react";
import { DetailsList } from "@/components/details-list";
import { MessagePage } from "@/components/message-page";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Skeleton } from "@/components/ui/skeleton";
import { Spinner } from "@/components/ui/spinner";
import { useDuration } from "@/hooks/use-duration";
import { useErrorMessage } from "@/hooks/use-error-message";
import { Link } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/errors";
import {
  appointmentQuery,
  cancelAppointment,
  type Appointment,
} from "@/lib/api/public";
import { formatDate, formatPrice, formatTime, localDateOf } from "@/lib/format";
import { cn } from "@/lib/utils";
import { useHashToken } from "@/hooks/use-hash-token";

export function ManageAppointment({ slug, id }: { slug: string; id: string }) {
  const t = useTranslations("manage");
  const tCommon = useTranslations("common");
  const errorMessage = useErrorMessage();
  const token = useHashToken();
  const query = useQuery(appointmentQuery(id, token ?? ""));

  if (query.data && token) {
    return <AppointmentDetails appointment={query.data} token={token} />;
  }

  // A missing, wrong or shortened link looks the same to the visitor, whichever check it failed.
  const isBadLink =
    token === "" ||
    (query.error instanceof ApiError &&
      !query.error.isTransient &&
      query.error.code !== "rate_limited");
  if (isBadLink) {
    return (
      <MessagePage title={t("invalidTitle")} text={t("invalidText")}>
        <Button asChild variant="outline" className="bg-card">
          <Link href={`/b/${slug}`}>{t("bookAgain")}</Link>
        </Button>
      </MessagePage>
    );
  }
  if (query.isError) {
    return (
      <MessagePage title={t("failedTitle")} text={errorMessage(query.error)}>
        <Button onClick={() => query.refetch()} disabled={query.isFetching}>
          {tCommon("retry")}
        </Button>
      </MessagePage>
    );
  }

  return (
    <div
      aria-busy
      className="mx-auto flex w-full max-w-xl flex-col gap-6 px-4 py-10 sm:px-6"
    >
      <span className="sr-only">{t("loading")}</span>
      <Skeleton className="h-9 w-48" />
      <Skeleton className="h-72 w-full rounded-2xl" />
    </div>
  );
}

function AppointmentDetails({
  appointment,
  token,
}: {
  appointment: Appointment;
  token: string;
}) {
  const t = useTranslations("manage");
  const tSummary = useTranslations("booking.summary");
  const tHeader = useTranslations("booking.header");
  const locale = useLocale();
  const duration = useDuration();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const heading = useRef<HTMLHeadingElement>(null);

  const { business, service, staff, status } = appointment;
  const { queryKey } = appointmentQuery(appointment.id, token);
  const zone = business.timeZoneId;
  const date = formatDate(appointment.localDate, locale);
  const time = formatTime(appointment.startUtc, zone, locale);
  const isCancelled =
    status === "CancelledByCustomer" || status === "CancelledByOwner";

  const cancel = useMutation({
    mutationFn: () => cancelAppointment(appointment.id, token),
    // Cancelling twice is the same as once, so trying again is safe.
    retry: (failures, error) =>
      failures < 2 && error instanceof ApiError && error.isTransient,
    networkMode: "always",
    onSuccess: (updated) => {
      queryClient.setQueryData(queryKey, updated);
      setOpen(false);
    },
    onError: (error) => {
      if (error instanceof ApiError && !error.isTransient) {
        queryClient.invalidateQueries({ queryKey });
      }
    },
  });

  // The button that opened the dialog is gone after cancelling, so focus moves to the new heading.
  const cancelled = cancel.isSuccess;
  useEffect(() => {
    if (cancelled) heading.current?.focus();
  }, [cancelled]);

  return (
    <div className="mx-auto flex w-full max-w-xl settle flex-col gap-6 px-4 py-10 pb-20 sm:px-6 sm:py-14">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1
          ref={heading}
          tabIndex={-1}
          className="text-3xl font-bold outline-none sm:text-4xl"
        >
          {isCancelled ? t("cancelledTitle") : t("title")}
        </h1>
        <span
          className={cn(
            "rounded-full px-4 py-1.5 text-sm font-semibold",
            status === "Confirmed"
              ? "bg-tint text-tint-foreground"
              : "bg-muted text-muted-foreground",
          )}
        >
          {t(`status.${status}`, { business: business.name })}
        </span>
      </div>

      <div className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
        <DetailsList
          rows={[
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
            { key: "date", label: tSummary("date"), value: date },
            { key: "time", label: tSummary("time"), value: time },
            {
              key: "duration",
              label: tSummary("duration"),
              value: duration(service.durationMinutes),
            },
            {
              key: "price",
              label: tSummary("price"),
              value: formatPrice(service.price, locale),
            },
          ]}
        />
      </div>

      <div className="flex flex-col gap-1">
        <p className="font-semibold">
          <bdi>{business.name}</bdi>
        </p>
        {business.address && (
          <p className="text-muted-foreground">
            <span className="sr-only">{tHeader("address")}: </span>
            <bdi>{business.address}</bdi>
          </p>
        )}
        {business.phone && (
          <a
            dir="ltr"
            href={`tel:${business.phone.replace(/[^\d+]/g, "")}`}
            className="inline-flex min-h-11 items-center self-start text-primary underline-offset-4 hover:underline"
          >
            {business.phone}
          </a>
        )}
      </div>

      {status === "Confirmed" && (
        <p className="text-muted-foreground">
          {appointment.canCancel
            ? t("cancelUntil", {
                date: formatDate(
                  localDateOf(appointment.cancelUntilUtc, zone),
                  locale,
                ),
                time: formatTime(appointment.cancelUntilUtc, zone, locale),
              })
            : t("cancelClosed", { business: business.name })}
        </p>
      )}

      {appointment.canCancel ? (
        <Dialog
          open={open}
          onOpenChange={(next) => {
            if (cancel.isPending) return;
            cancel.reset();
            setOpen(next);
          }}
        >
          <DialogTrigger asChild>
            <Button variant="destructive" size="lg" className="self-start">
              {t("cancel")}
            </Button>
          </DialogTrigger>
          <DialogContent showCloseButton={false}>
            <DialogHeader>
              <DialogTitle className="text-lg">{t("confirmTitle")}</DialogTitle>
              <DialogDescription className="text-base">
                {t("confirmText", {
                  service: service.name,
                  date,
                  time,
                })}
              </DialogDescription>
            </DialogHeader>
            {cancel.isError && (
              <Alert variant="destructive">
                <AlertDescription className="text-base text-current">
                  {errorMessage(cancel.error)}
                </AlertDescription>
              </Alert>
            )}
            <DialogFooter>
              <Button
                variant="outline"
                disabled={cancel.isPending}
                onClick={() => setOpen(false)}
              >
                {t("keep")}
              </Button>
              <Button
                variant="destructive"
                disabled={cancel.isPending}
                onClick={() => cancel.mutate()}
              >
                {cancel.isPending && (
                  <Spinner aria-hidden data-icon="inline-start" />
                )}
                {cancel.isPending ? t("cancelling") : t("confirmCancel")}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>
      ) : (
        status !== "Confirmed" && (
          <Button asChild size="lg" className="self-start">
            <Link href={`/b/${business.slug}`}>{t("bookAgain")}</Link>
          </Button>
        )
      )}
    </div>
  );
}
