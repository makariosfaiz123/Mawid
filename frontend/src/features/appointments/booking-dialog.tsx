"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef, useState, type SubmitEvent } from "react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { z } from "zod";
import { FormAlert } from "@/components/form-alert";
import {
  AreaField,
  SelectField,
  TextField,
  showServerErrors,
} from "@/components/form-fields";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldError, FieldGroup } from "@/components/ui/field";
import { Times } from "@/features/booking/time-step";
import { useAttemptKey } from "@/hooks/use-attempt-key";
import { useErrorMessage } from "@/hooks/use-error-message";
import { Link } from "@/i18n/navigation";
import {
  createManualBooking,
  ownerSlotsQuery,
  refreshSchedule,
} from "@/lib/api/appointments";
import { ApiError } from "@/lib/api/errors";
import type { OwnerService, OwnerStaff } from "@/lib/api/owner";
import type { Booking, CreateBooking } from "@/lib/api/public";
import { normalizeEgyptianMobile } from "@/lib/phone";

const ANYONE = "";

/** The API's rules for a booking made by the owner. Each message is a key under `formErrors`. */
const schema = z.object({
  name: z.string().trim().min(2, "nameLength").max(100, "nameLength"),
  phone: z
    .string()
    .refine((value) => normalizeEgyptianMobile(value) !== null, "phoneInvalid"),
  email: z
    .string()
    .trim()
    .max(254, "emailInvalid")
    .pipe(z.union([z.literal(""), z.email("emailInvalid")], "emailInvalid")),
  notes: z.string().trim().max(500, "serverRejected"),
});
type Values = z.infer<typeof schema>;

/** Books for a customer who called or walked in. */
export function BookingDialog({
  services,
  staff,
  initial,
  isPaused,
  timeZone,
  onClose,
  onBooked,
}: {
  services: readonly OwnerService[];
  staff: readonly OwnerStaff[];
  initial: { date: string; staffId: string | null };
  isPaused: boolean;
  timeZone: string;
  onClose: () => void;
  onBooked: (booking: Booking) => void;
}) {
  const t = useTranslations("owner.schedule.form");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("formErrors");
  const locale = useLocale();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const attempt = useAttemptKey();

  const offering = (serviceId: string) =>
    staff.filter(
      (person) => person.isActive && person.serviceIds.includes(serviceId),
    );
  const bookable = services.filter(
    (service) => service.isActive && offering(service.id).length > 0,
  );
  const [serviceId, setServiceId] = useState(
    () =>
      bookable.find((service) =>
        offering(service.id).some((person) => person.id === initial.staffId),
      )?.id ??
      bookable[0]?.id ??
      "",
  );
  const people = offering(serviceId);
  const [wantedStaffId, setStaffId] = useState(initial.staffId ?? ANYONE);
  // Someone who does not offer the chosen service cannot stay selected.
  const staffId = people.some((person) => person.id === wantedStaffId)
    ? wantedStaffId
    : ANYONE;
  const [date, setDate] = useState(initial.date);
  const [startUtc, setStartUtc] = useState<string | null>(null);
  const [timeProblem, setTimeProblem] = useState<"missing" | "taken" | null>(
    null,
  );

  const slots = useQuery({
    ...ownerSlotsQuery(serviceId, staffId || null, date),
    enabled: serviceId !== "" && date !== "" && !isPaused,
  });
  // A time that is no longer offered cannot stay selected.
  const chosen =
    slots.data?.some((slot) => slot.startUtc === startUtc) === false
      ? null
      : startUtc;

  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { name: "", phone: "", email: "", notes: "" },
  });
  const { errors } = form.formState;

  // The list starts in the morning; the times that matter to someone at the door are the next ones.
  const times = useRef<HTMLDivElement>(null);
  const firstLoad = slots.isSuccess ? `${serviceId}${staffId}${date}` : null;
  useEffect(() => {
    if (!firstLoad || !times.current) return;
    const now = new Date().toISOString();
    const next = [
      ...times.current.querySelectorAll<HTMLElement>("[data-start]"),
    ].find((button) => (button.dataset.start ?? "") >= now);
    times.current.scrollTop = next
      ? next.offsetTop - times.current.offsetTop - 44
      : 0;
  }, [firstLoad]);

  const book = useMutation({
    mutationFn: ({ body, key }: { body: CreateBooking; key: string }) =>
      createManualBooking(body, key),
    networkMode: "always",
    onSuccess: async (booking) => {
      attempt.finish();
      toast.success(t("saved", { name: booking.customer.name }));
      onBooked(booking);
      await refreshSchedule(queryClient);
    },
    onError: async (error) => {
      if (!(error instanceof ApiError)) return;
      if (error.code === "slot_taken") {
        setStartUtc(null);
        setTimeProblem("taken");
        times.current?.focus();
        await slots.refetch();
      } else {
        const fields = Object.fromEntries(
          Object.entries(error.fields).map(([name, messages]) => [
            name.replace(/^customer\./, ""),
            messages,
          ]),
        );
        showServerErrors(form, new ApiError(error.status, error.code, fields), [
          "name",
          "phone",
          "email",
          "notes",
        ]);
      }
    },
  });

  const send = ({ name, phone, email, notes }: Values) => {
    if (!chosen) {
      setTimeProblem("missing");
      times.current?.focus();
      return;
    }
    const body: CreateBooking = {
      serviceId,
      staffId: staffId || null,
      startUtc: chosen,
      customer: { name, phone, email: email || null },
      language: locale,
      notes: notes || null,
    };
    book.mutate({ body, key: attempt.keyFor(body) });
  };
  const submit = (event: SubmitEvent<HTMLFormElement>) =>
    form.handleSubmit(send, () => !chosen && setTimeProblem("missing"))(event);

  const change = (apply: () => void) => {
    apply();
    setStartUtc(null);
    setTimeProblem(null);
  };

  const blocked = isPaused ? "paused" : bookable.length === 0 && "noServices";
  return (
    <Dialog open onOpenChange={(open) => !open && !book.isPending && onClose()}>
      <DialogContent
        showCloseButton={false}
        className="max-h-[calc(100dvh-1.5rem)] overflow-y-auto sm:max-w-lg"
      >
        <DialogHeader>
          <DialogTitle className="text-xl font-bold">{t("title")}</DialogTitle>
          <DialogDescription className="text-base">
            {blocked ? t(blocked) : t("text")}
          </DialogDescription>
        </DialogHeader>
        {blocked ? (
          <DialogFooter>
            <Button variant="outline" onClick={onClose}>
              {tCommon("close")}
            </Button>
            {isPaused && (
              <Button asChild>
                <Link href="/dashboard/settings">{t("openSettings")}</Link>
              </Button>
            )}
          </DialogFooter>
        ) : (
          <form
            noValidate
            onSubmit={submit}
            className="flex min-w-0 flex-col gap-6"
          >
            <FieldGroup>
              <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
                <SelectField
                  id="booking-service"
                  label={t("service")}
                  value={serviceId}
                  onChange={(event) =>
                    change(() => setServiceId(event.target.value))
                  }
                >
                  {bookable.map((service) => (
                    <option key={service.id} value={service.id}>
                      {service.name}
                    </option>
                  ))}
                </SelectField>
                <SelectField
                  id="booking-staff"
                  label={t("staff")}
                  value={staffId}
                  onChange={(event) =>
                    change(() => setStaffId(event.target.value))
                  }
                >
                  <option value={ANYONE}>{t("anyStaff")}</option>
                  {people.map((person) => (
                    <option key={person.id} value={person.id}>
                      {person.name}
                    </option>
                  ))}
                </SelectField>
              </div>
              <TextField
                id="booking-date"
                type="date"
                label={t("date")}
                value={date}
                onChange={(event) => change(() => setDate(event.target.value))}
              />
              <div className="flex flex-col gap-2">
                <p id="booking-times" className="text-sm font-medium">
                  {t("time")}
                </p>
                {timeProblem === "taken" && (
                  <FormAlert tone="info">{t("taken")}</FormAlert>
                )}
                <div
                  ref={times}
                  role="group"
                  aria-labelledby="booking-times"
                  aria-describedby={
                    timeProblem === "missing" ? "booking-times-note" : undefined
                  }
                  tabIndex={-1}
                  className="max-h-64 overflow-y-auto overscroll-contain rounded-xl border p-3 outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
                >
                  <Times
                    query={slots}
                    timeZone={timeZone}
                    selected={chosen}
                    empty={t("noTimes")}
                    onSelect={(value) => {
                      setStartUtc(value);
                      setTimeProblem(null);
                    }}
                  />
                </div>
                {timeProblem === "missing" && (
                  <FieldError id="booking-times-note">
                    {tErrors("timeRequired")}
                  </FieldError>
                )}
              </div>
              <TextField
                {...form.register("name")}
                id="booking-name"
                label={t("name")}
                error={errors.name?.message}
                maxLength={100}
                autoComplete="off"
              />
              <TextField
                {...form.register("phone")}
                id="booking-phone"
                label={t("phone")}
                error={errors.phone?.message}
                ltr
                type="tel"
                inputMode="tel"
                autoComplete="off"
              />
              <TextField
                {...form.register("email")}
                id="booking-email"
                label={t("email")}
                hint={t("emailHint")}
                error={errors.email?.message}
                ltr
                type="email"
                inputMode="email"
                autoComplete="off"
              />
              <AreaField
                {...form.register("notes")}
                id="booking-notes"
                label={t("notes")}
                hint={t("notesHint")}
                error={errors.notes?.message}
                maxLength={500}
              />
              {book.isError &&
                !(
                  book.error instanceof ApiError &&
                  book.error.code === "slot_taken"
                ) && <FormAlert>{errorMessage(book.error)}</FormAlert>}
            </FieldGroup>
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={book.isPending}
                onClick={onClose}
              >
                {tCommon("cancel")}
              </Button>
              <SubmitButton
                variant="sun"
                pending={book.isPending}
                pendingLabel={t("pending")}
              >
                {t("submit")}
              </SubmitButton>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  );
}
