"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useForm, useFormState } from "react-hook-form";
import { toast } from "sonner";
import { z } from "zod";
import { FormAlert } from "@/components/form-alert";
import {
  AreaField,
  SelectField,
  TextField,
  showServerErrors,
} from "@/components/form-fields";
import { LoadFailed } from "@/components/load-failed";
import { FieldGroup } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import { Switch } from "@/components/ui/switch";
import { nameRule } from "@/features/auth/schemas";
import { useDuration } from "@/hooks/use-duration";
import { useErrorMessage } from "@/hooks/use-error-message";
import {
  businessQuery,
  meQuery,
  updateBusiness,
  type BusinessInput,
  type OwnerBusiness,
} from "@/lib/api/owner";
import { formatNumber } from "@/lib/format";
import { publicLink } from "./copy-link";
import { PageHeading } from "./page-heading";
import { SaveBar } from "./save-bar";

const HOUR = 60;
const DAY = 24 * HOUR;
/** Choices people actually use. A value set another way is kept and added to the list. */
const NOTICE = [
  0,
  30,
  HOUR,
  2 * HOUR,
  3 * HOUR,
  6 * HOUR,
  12 * HOUR,
  DAY,
  2 * DAY,
  3 * DAY,
  7 * DAY,
];
const ADVANCE = [7, 14, 30, 60, 90];

const withCurrent = (choices: readonly number[], current: number | string) =>
  [...new Set([...choices, Number(current)])].sort((a, b) => a - b);

const schema = z.object({
  name: nameRule,
  description: z.string().trim().max(500, "serverRejected"),
  phone: z.string().trim().max(20, "serverRejected"),
  address: z.string().trim().max(200, "serverRejected"),
  minNoticeMinutes: z.string(),
  maxAdvanceDays: z.string(),
  cancellationCutoffMinutes: z.string(),
});
type Values = z.infer<typeof schema>;

const toValues = (business: OwnerBusiness): Values => ({
  name: business.name,
  description: business.description ?? "",
  phone: business.phone ?? "",
  address: business.address ?? "",
  minNoticeMinutes: String(business.minNoticeMinutes),
  maxAdvanceDays: String(business.maxAdvanceDays),
  cancellationCutoffMinutes: String(business.cancellationCutoffMinutes),
});

/** Saves the business and tells the rest of the dashboard about its new name and state. */
function useSaveBusiness() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: BusinessInput) => updateBusiness(input),
    networkMode: "always",
    onSuccess: (business) => {
      queryClient.setQueryData(businessQuery.queryKey, business);
      queryClient.setQueryData(
        meQuery.queryKey,
        (me) => me && { ...me, business },
      );
    },
  });
}

/** One switch that stops new bookings at once. It sends the saved details, not what is being typed below. */
function AcceptingSwitch({ business }: { business: OwnerBusiness }) {
  const t = useTranslations("owner.settings");
  const errorMessage = useErrorMessage();
  const save = useSaveBusiness();
  const shown = save.isPending
    ? (save.variables.isActive ?? business.isActive)
    : business.isActive;

  return (
    <section className="flex items-center justify-between gap-6 rounded-3xl bg-card p-5 shadow-card sm:p-7">
      <div>
        <h2 id="accepting" className="text-xl font-bold">
          {shown ? t("acceptingOn") : t("acceptingOff")}
        </h2>
        <p id="accepting-text" className="mt-1 text-muted-foreground">
          {shown ? t("acceptingOnText") : t("acceptingOffText")}
        </p>
      </div>
      <Switch
        checked={shown}
        disabled={save.isPending}
        aria-label={t("accepting")}
        aria-describedby="accepting-text"
        onCheckedChange={(isActive) =>
          save.mutate(
            {
              name: business.name,
              description: business.description,
              phone: business.phone,
              address: business.address,
              minNoticeMinutes: business.minNoticeMinutes,
              maxAdvanceDays: business.maxAdvanceDays,
              cancellationCutoffMinutes: business.cancellationCutoffMinutes,
              isActive,
            },
            { onError: (error) => toast.error(errorMessage(error)) },
          )
        }
      />
    </section>
  );
}

function BusinessForm({ business }: { business: OwnerBusiness }) {
  const t = useTranslations("owner.settings");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const duration = useDuration();
  const errorMessage = useErrorMessage();
  const save = useSaveBusiness();
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: toValues(business),
  });
  const { errors, isDirty } = useFormState({ control: form.control });

  const submit = form.handleSubmit((values) =>
    save.mutate(
      {
        name: values.name,
        description: values.description || null,
        phone: values.phone || null,
        address: values.address || null,
        minNoticeMinutes: Number(values.minNoticeMinutes),
        maxAdvanceDays: Number(values.maxAdvanceDays),
        cancellationCutoffMinutes: Number(values.cancellationCutoffMinutes),
        isActive: business.isActive,
      },
      {
        onSuccess: (saved) => {
          form.reset(toValues(saved));
          toast.success(t("saved"));
        },
        onError: (error) =>
          showServerErrors(form, error, [
            "name",
            "description",
            "phone",
            "address",
          ]),
      },
    ),
  );
  const durations = (current: number | string) =>
    withCurrent(NOTICE, current).map((minutes) => (
      <option key={minutes} value={minutes}>
        {minutes === 0 ? t("none") : duration(minutes)}
      </option>
    ));

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-6">
      <section className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
        <h2 className="mb-5 text-xl font-bold">{t("detailsTitle")}</h2>
        <FieldGroup>
          <TextField
            {...form.register("name")}
            id="business-name"
            label={t("name")}
            error={errors.name?.message}
            maxLength={100}
            autoComplete="organization"
          />
          <AreaField
            {...form.register("description")}
            id="business-description"
            label={t("description")}
            hint={t("descriptionHint")}
            error={errors.description?.message}
            maxLength={500}
          />
          <div className="grid grid-cols-1 items-start gap-5 sm:grid-cols-2">
            <TextField
              {...form.register("phone")}
              id="business-phone"
              label={t("phone")}
              error={errors.phone?.message}
              ltr
              type="tel"
              inputMode="tel"
              maxLength={20}
              autoComplete="tel"
            />
            <TextField
              {...form.register("address")}
              id="business-address"
              label={t("address")}
              error={errors.address?.message}
              maxLength={200}
              autoComplete="street-address"
            />
          </div>
          <p className="text-sm text-muted-foreground">
            {t.rich("link", {
              link: () => (
                <bdi dir="ltr" className="font-medium text-foreground">
                  {publicLink(business.slug).replace(/^https?:\/\//, "")}
                </bdi>
              ),
            })}
          </p>
        </FieldGroup>
      </section>

      <section className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
        <h2 className="mb-5 text-xl font-bold">{t("rulesTitle")}</h2>
        <FieldGroup>
          <SelectField
            {...form.register("minNoticeMinutes")}
            id="business-notice"
            label={t("minNotice")}
            hint={t("minNoticeHint")}
          >
            {durations(business.minNoticeMinutes)}
          </SelectField>
          <SelectField
            {...form.register("maxAdvanceDays")}
            id="business-advance"
            label={t("maxAdvance")}
            hint={t("maxAdvanceHint")}
          >
            {withCurrent(ADVANCE, business.maxAdvanceDays).map((days) => (
              <option key={days} value={days}>
                {tCommon("days", {
                  count: days,
                  value: formatNumber(days, locale),
                })}
              </option>
            ))}
          </SelectField>
          <SelectField
            {...form.register("cancellationCutoffMinutes")}
            id="business-cutoff"
            label={t("cutoff")}
            hint={t("cutoffHint")}
          >
            {durations(business.cancellationCutoffMinutes)}
          </SelectField>
        </FieldGroup>
      </section>

      {save.isError && <FormAlert>{errorMessage(save.error)}</FormAlert>}
      <SaveBar
        visible={isDirty}
        pending={save.isPending}
        onSave={submit}
        onReset={() => {
          save.reset();
          form.reset(toValues(business));
        }}
      />
    </form>
  );
}

export function SettingsPage() {
  const t = useTranslations("owner.settings");
  const business = useQuery(businessQuery);

  return (
    <>
      <PageHeading title={t("title")} />
      {business.isError && !business.data ? (
        <LoadFailed error={business.error} onRetry={() => business.refetch()} />
      ) : !business.data ? (
        <div aria-busy className="flex flex-col gap-6">
          <Skeleton className="h-28 rounded-3xl" />
          <Skeleton className="h-96 rounded-3xl" />
        </div>
      ) : (
        <div className="flex flex-col gap-6">
          <AcceptingSwitch business={business.data} />
          <BusinessForm business={business.data} />
        </div>
      )}
    </>
  );
}
