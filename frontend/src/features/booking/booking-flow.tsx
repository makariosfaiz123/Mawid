"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useSearchParams } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { useForm } from "react-hook-form";
import { DetailsList, type DetailRow } from "@/components/details-list";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";
import { useDuration } from "@/hooks/use-duration";
import { useErrorMessage } from "@/hooks/use-error-message";
import { ApiError } from "@/lib/api/errors";
import {
  availabilityKey,
  createBooking,
  slotsQuery,
  type Booking,
  type Business,
  type CreateBooking,
} from "@/lib/api/public";
import {
  formatDate,
  formatNumber,
  formatPrice,
  formatTime,
} from "@/lib/format";
import { BookingDone } from "./booking-done";
import { DetailsForm } from "./details-form";
import { DETAILS_FIELDS, detailsSchema, type Details } from "./details-schema";
import { ServiceOptions, StaffOptions } from "./options";
import { StepProgress } from "./step-progress";
import {
  ANY_STAFF,
  furthestStep,
  resolveStep,
  type Selection,
  type Step,
} from "./steps";
import { TimeStep } from "./time-step";
import { useSlotUpdates } from "./use-slot-updates";

const NO_DETAILS: Details = { name: "", phone: "", email: "", notes: "" };

/** Works on plain http too, unlike `crypto.randomUUID`. */
const newKey = () =>
  Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) =>
    byte.toString(16).padStart(2, "0"),
  ).join("");

const isTransient = (error: unknown) =>
  error instanceof ApiError && error.isTransient;

export function BookingFlow({
  business,
  initialSelection,
}: {
  business: Business;
  initialSelection: Selection;
}) {
  const t = useTranslations("booking");
  const locale = useLocale();
  const duration = useDuration();
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const requestedStep = useSearchParams().get("step");

  const [selection, setSelection] = useState(initialSelection);
  const [firstStep] = useState(() => furthestStep(initialSelection, false));
  const [details, setDetails] = useState<Details | null>(null);
  const [notice, setNotice] = useState<"taken" | "outsideWindow" | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [booking, setBooking] = useState<Booking | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const attempt = useRef({ payload: "", key: "" });

  const form = useForm<Details>({
    resolver: zodResolver(detailsSchema),
    defaultValues: NO_DETAILS,
    mode: "onTouched",
  });

  const scope = {
    slug: business.slug,
    serviceId: selection.serviceId ?? "",
    staffId: selection.staffId ?? null,
  };
  const slots = useQuery(slotsQuery(scope, selection.date));

  const submit = useMutation({
    mutationFn: ({ body, key }: { body: CreateBooking; key: string }) =>
      createBooking(business.slug, body, key),
    // Retries reuse the key, so a booking whose answer got lost is returned instead of made twice.
    retry: (failures, error) => failures < 2 && isTransient(error),
    retryDelay: (failures) => 1500 * (failures + 1),
    networkMode: "always",
    onSuccess: (created) => {
      setBooking(created);
      attempt.current = { payload: "", key: "" };
      // A refresh now starts a new booking instead of reporting the visitor's own time as taken.
      window.history.replaceState(null, "", window.location.pathname);
      queryClient.invalidateQueries({
        queryKey: availabilityKey(business.slug),
      });
    },
    onError: (error) => {
      if (!(error instanceof ApiError)) return;
      if (
        error.code === "slot_taken" ||
        error.code === "outside_booking_window"
      ) {
        const next = { ...selection, startUtc: null };
        setSelection(next);
        setNotice(error.code === "slot_taken" ? "taken" : "outsideWindow");
        queryClient.invalidateQueries({
          queryKey: availabilityKey(business.slug),
        });
        goTo("time", next);
      } else if (error.code === "validation_failed") {
        const rejected = DETAILS_FIELDS.filter(
          (field) => error.fields[`customer.${field}`] ?? error.fields[field],
        );
        if (rejected.length > 0) {
          rejected.forEach((field) =>
            form.setError(field, { message: "serverRejected" }),
          );
          setDetails(null);
          goTo("details");
        }
      }
    },
  });

  // Our own booking also removes the time from the list, so an open attempt must not read that as "someone took it".
  const attemptOpen = submit.isPending || isTransient(submit.error);
  const isTaken =
    selection.startUtc !== null &&
    slots.data !== undefined &&
    !booking &&
    !attemptOpen &&
    !slots.data.some((slot) => slot.startUtc === selection.startUtc);
  if (isTaken) {
    setSelection({ ...selection, startUtc: null });
    setNotice("taken");
  }

  const { startUtc } = selection;
  const furthest = furthestStep(selection, details !== null);
  const step = resolveStep(requestedStep ?? firstStep, furthest);

  /** The address holds the choices, so back, refresh and switching language keep them. */
  function writeAddress(
    target: Step,
    chosen: Selection,
    method: "pushState" | "replaceState" = "pushState",
  ) {
    const params = new URLSearchParams();
    if (chosen.serviceId) params.set("service", chosen.serviceId);
    if (chosen.staffId !== undefined) {
      params.set("staff", chosen.staffId ?? ANY_STAFF);
    }
    if (chosen.date) params.set("date", chosen.date);
    if (chosen.startUtc) params.set("time", chosen.startUtc);
    params.set("step", target);
    window.history[method](null, "", `?${params}`);
  }

  function goTo(target: Step, chosen: Selection = selection) {
    if (!isTransient(submit.error) || target !== "review") submit.reset();
    writeAddress(target, chosen);
  }

  function choose(change: Partial<Selection>, target: Step) {
    const next = { ...selection, ...change };
    setSelection(next);
    setNotice(null);
    goTo(target, next);
  }

  // Each new step starts at its heading, for the eye and for screen readers.
  const shownStep = useRef(step);
  useEffect(() => {
    if (shownStep.current === step) return;
    shownStep.current = step;
    heading.current?.focus({ preventScroll: true });
    heading.current?.scrollIntoView({ block: "center" });
  }, [step]);

  useSlotUpdates(business.slug, async () => {
    const { queryKey } = slotsQuery(scope, selection.date);
    const before = queryClient.getQueryData(queryKey)?.length;
    await queryClient.invalidateQueries({
      queryKey: availabilityKey(business.slug),
    });
    const after = queryClient.getQueryData(queryKey)?.length;
    if (before !== undefined && after !== undefined && before !== after) {
      setAnnouncement(
        t("time.updated", { value: formatNumber(after, locale) }),
      );
    }
  });

  if (booking) {
    return (
      <BookingDone
        business={business}
        booking={booking}
        onRestart={() => {
          setBooking(null);
          setDetails(null);
          submit.reset();
          choose({ staffId: undefined, date: null, startUtc: null }, "service");
        }}
      />
    );
  }

  const service = business.services.find(
    (item) => item.id === selection.serviceId,
  );
  const person = business.staff.find((item) => item.id === selection.staffId);
  const staffName =
    selection.staffId === null ? t("staff.any") : person && person.name;
  const cutoff = Number(business.bookingRules.cancellationCutoffMinutes);

  const chosenRows: DetailRow[] = [
    service && {
      key: "service",
      label: t("summary.service"),
      value: <bdi>{service.name}</bdi>,
      onEdit: () => goTo("service"),
    },
    staffName && {
      key: "staff",
      label: t("summary.staff"),
      value: <bdi>{staffName}</bdi>,
      onEdit: () => goTo("staff"),
    },
    selection.date &&
      startUtc && {
        key: "time",
        label: t("steps.time"),
        value: t("time.chosen", {
          date: formatDate(selection.date, locale),
          time: formatTime(startUtc, business.timeZoneId, locale),
        }),
        onEdit: () => goTo("time"),
      },
  ].filter((row) => !!row);

  const priceRows: DetailRow[] = service
    ? [
        {
          key: "duration",
          label: t("summary.duration"),
          value: duration(service.durationMinutes),
        },
        {
          key: "price",
          label: t("summary.price"),
          value: formatPrice(service.price, locale),
        },
      ]
    : [];

  const confirm = () => {
    if (!service || !startUtc || !details) return;
    const body: CreateBooking = {
      serviceId: service.id,
      staffId: selection.staffId ?? null,
      startUtc,
      customer: {
        name: details.name,
        phone: details.phone,
        email: details.email,
      },
      language: locale,
      notes: details.notes || null,
    };
    const payload = JSON.stringify(body);
    if (attempt.current.payload !== payload) {
      attempt.current = { payload, key: newKey() };
    }
    submit.mutate({ body, key: attempt.current.key });
  };

  return (
    <div className="flex flex-col gap-8">
      <StepProgress current={step} furthest={furthest} onGoTo={goTo} />

      <div className="grid grid-cols-1 items-start gap-8 lg:grid-cols-[minmax(0,1fr)_17rem]">
        <section key={step} className="min-w-0 settle">
          <h2
            ref={heading}
            tabIndex={-1}
            className="mb-6 text-2xl font-bold outline-none sm:text-3xl"
          >
            {t(`headings.${step}`)}
          </h2>

          {step === "service" && (
            <ServiceOptions
              services={business.services}
              selectedId={selection.serviceId}
              onSelect={(serviceId) => {
                const keepsStaff =
                  selection.staffId === null ||
                  !!person?.serviceIds.includes(serviceId);
                choose(
                  serviceId === selection.serviceId
                    ? {}
                    : {
                        serviceId,
                        staffId: keepsStaff ? selection.staffId : undefined,
                        startUtc: null,
                      },
                  "staff",
                );
              }}
            />
          )}

          {step === "staff" && (
            <StaffOptions
              staff={business.staff.filter((item) =>
                item.serviceIds.includes(selection.serviceId ?? ""),
              )}
              selectedId={selection.staffId}
              onSelect={(staffId) =>
                choose(
                  staffId === selection.staffId
                    ? {}
                    : { staffId, startUtc: null },
                  "time",
                )
              }
            />
          )}

          {step === "time" && (
            <>
              {notice && (
                <Alert className="mb-5 bg-tint text-tint-foreground">
                  <AlertDescription className="text-base text-current">
                    {t(`time.${notice}`)}
                  </AlertDescription>
                </Alert>
              )}
              <TimeStep
                business={business}
                scope={scope}
                date={selection.date}
                startUtc={startUtc}
                slots={slots}
                onDateChange={(date) => {
                  if (date !== selection.date) {
                    const next = { ...selection, date, startUtc: null };
                    setSelection(next);
                    setNotice(null);
                    writeAddress("time", next, "replaceState");
                  }
                }}
                onSelect={(time) => choose({ startUtc: time }, "details")}
              />
            </>
          )}

          {step === "details" && (
            <DetailsForm
              form={form}
              businessName={business.name}
              onSubmit={(values) => {
                setDetails(values);
                goTo("review");
              }}
            />
          )}

          {step === "review" && details && (
            <div className="flex flex-col gap-5">
              <div className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
                <DetailsList
                  rows={[
                    ...chosenRows,
                    ...priceRows,
                    {
                      key: "name",
                      label: t("summary.name"),
                      value: <bdi>{details.name}</bdi>,
                      onEdit: () => goTo("details"),
                    },
                    {
                      key: "phone",
                      label: t("summary.phone"),
                      value: <bdi dir="ltr">{details.phone}</bdi>,
                      onEdit: () => goTo("details"),
                    },
                    {
                      key: "email",
                      label: t("summary.email"),
                      value: <bdi dir="ltr">{details.email}</bdi>,
                      onEdit: () => goTo("details"),
                    },
                    ...(details.notes
                      ? [
                          {
                            key: "notes",
                            label: t("summary.notes"),
                            value: <bdi>{details.notes}</bdi>,
                            onEdit: () => goTo("details"),
                          },
                        ]
                      : []),
                  ]}
                />
              </div>
              <p className="text-sm text-muted-foreground">
                {cutoff > 0
                  ? t("review.cancelPolicy", {
                      duration: duration(cutoff),
                    })
                  : t("review.cancelPolicyAnytime")}
              </p>
              {submit.isError && (
                <Alert variant="destructive">
                  <AlertDescription className="text-base text-current">
                    {errorMessage(submit.error)}
                  </AlertDescription>
                </Alert>
              )}
              <Button
                size="lg"
                variant="sun"
                className="sm:self-start"
                disabled={submit.isPending}
                onClick={confirm}
              >
                {submit.isPending && (
                  <Spinner aria-hidden data-icon="inline-start" />
                )}
                {submit.isPending
                  ? t("review.confirming")
                  : t("review.confirm")}
              </Button>
            </div>
          )}
        </section>

        {step !== "review" && (
          <aside
            aria-label={t("summary.title")}
            className="hidden rounded-3xl bg-card p-6 shadow-card lg:sticky lg:top-6 lg:block"
          >
            <h2 className="mb-3 font-semibold">{t("summary.title")}</h2>
            {chosenRows.length === 0 ? (
              <p className="text-sm text-muted-foreground">
                {t("summary.empty")}
              </p>
            ) : (
              <DetailsList
                narrow
                rows={[...chosenRows, ...priceRows].map((row) => ({
                  ...row,
                  onEdit: undefined,
                }))}
              />
            )}
          </aside>
        )}
      </div>
      <p aria-live="polite" className="sr-only">
        {announcement}
      </p>
    </div>
  );
}
