"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PalmtreeIcon, Trash2Icon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { ConfirmDialog } from "@/components/confirm-dialog";
import { FormAlert } from "@/components/form-alert";
import { TextField, showServerErrors } from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useErrorMessage } from "@/hooks/use-error-message";
import {
  addTimeOff,
  deleteTimeOff,
  timeOffQuery,
  type TimeOff as Entry,
} from "@/lib/api/owner";
import {
  addDays,
  formatDateRange,
  formatNumber,
  localDateOf,
} from "@/lib/format";

const MAX_DAYS = 366;

type Values = { startDate: string; endDate: string; reason: string };

/** Days a person is away. Bookings already made on those days stay, so the owner is told about them. */
export function TimeOff({
  staffId,
  timeZone,
}: {
  staffId: string;
  timeZone: string;
}) {
  const t = useTranslations("owner.timeOff");
  const locale = useLocale();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const query = useQuery(timeOffQuery(staffId));
  const [removing, setRemoving] = useState<Entry | null>(null);
  const today = localDateOf(new Date(), timeZone);

  const form = useForm<Values>({
    defaultValues: { startDate: "", endDate: "", reason: "" },
  });
  const { errors } = form.formState;
  const refresh = () => queryClient.invalidateQueries(timeOffQuery(staffId));

  const add = useMutation({
    mutationFn: ({ startDate, endDate, reason }: Values) =>
      addTimeOff(staffId, {
        startDate,
        endDate: endDate || startDate,
        reason: reason.trim() || null,
      }),
    networkMode: "always",
    onSuccess: async () => {
      await refresh();
      form.reset();
      toast.success(t("saved"));
    },
    onError: (error) =>
      showServerErrors(form, error, ["startDate", "endDate", "reason"]),
  });
  const remove = useMutation({
    mutationFn: deleteTimeOff,
    networkMode: "always",
    onSuccess: async () => {
      await refresh();
      setRemoving(null);
      add.reset();
      toast.success(t("removed"));
    },
  });

  const upcoming = query.data?.filter(({ endDate }) => endDate >= today) ?? [];
  const conflicts = add.data?.conflictingAppointmentIds.length ?? 0;

  return (
    <div className="flex flex-col gap-6">
      {query.isError && !query.data ? (
        <LoadFailed error={query.error} onRetry={() => query.refetch()} />
      ) : !query.data ? (
        <Skeleton className="h-14 rounded-xl" />
      ) : upcoming.length === 0 ? (
        <p className="text-muted-foreground">{t("empty")}</p>
      ) : (
        <ul className="flex flex-col gap-2">
          {upcoming.map((entry) => (
            <li
              key={entry.id}
              className="flex items-center gap-4 rounded-2xl bg-muted py-2 ps-5 pe-2"
            >
              <PalmtreeIcon
                aria-hidden
                className="size-5 shrink-0 text-primary"
              />
              <div className="min-w-0 flex-1 py-1">
                <p className="font-semibold">
                  {formatDateRange(entry.startDate, entry.endDate, locale)}
                </p>
                {entry.reason && (
                  <p className="text-sm wrap-anywhere text-muted-foreground">
                    <bdi>{entry.reason}</bdi>
                  </p>
                )}
              </div>
              <Button
                variant="ghost"
                size="icon"
                aria-label={t("removeName", {
                  dates: formatDateRange(
                    entry.startDate,
                    entry.endDate,
                    locale,
                  ),
                })}
                title={t("remove")}
                onClick={() => {
                  remove.reset();
                  setRemoving(entry);
                }}
              >
                <Trash2Icon aria-hidden />
              </Button>
            </li>
          ))}
        </ul>
      )}

      {conflicts > 0 && (
        <div role="status">
          <FormAlert tone="info">
            {t("conflicts", {
              count: conflicts,
              value: formatNumber(conflicts, locale),
            })}
          </FormAlert>
        </div>
      )}

      <form
        noValidate
        onSubmit={form.handleSubmit((values) => add.mutate(values))}
        className="flex flex-col gap-5"
      >
        {add.isError && <FormAlert>{errorMessage(add.error)}</FormAlert>}
        <div className="grid grid-cols-1 items-start gap-5 sm:grid-cols-2">
          <TextField
            {...form.register("startDate", {
              validate: (value) =>
                value === "" ? "dateRequired" : value >= today || "datePast",
              deps: ["endDate"],
            })}
            id="time-off-start"
            type="date"
            min={today}
            label={t("from")}
            error={errors.startDate?.message}
          />
          <TextField
            {...form.register("endDate", {
              validate: (value, { startDate }) =>
                value === "" ||
                startDate === "" ||
                (value < startDate
                  ? "dateOrder"
                  : value < addDays(startDate, MAX_DAYS) || "dateRange"),
            })}
            id="time-off-end"
            type="date"
            min={today}
            label={t("to")}
            hint={t("toHint")}
            error={errors.endDate?.message}
          />
        </div>
        <TextField
          {...form.register("reason")}
          id="time-off-reason"
          label={t("reason")}
          hint={t("reasonHint")}
          error={errors.reason?.message}
          maxLength={200}
          autoComplete="off"
        />
        <SubmitButton
          className="self-start"
          pending={add.isPending}
          pendingLabel={t("adding")}
        >
          {t("add")}
        </SubmitButton>
      </form>

      <ConfirmDialog
        open={removing !== null}
        onClose={() => setRemoving(null)}
        title={t("removeTitle")}
        text={t("removeText")}
        confirmLabel={t("remove")}
        pendingLabel={t("removing")}
        pending={remove.isPending}
        error={remove.isError ? errorMessage(remove.error) : undefined}
        onConfirm={() => removing && remove.mutate(removing.id)}
      />
    </div>
  );
}
