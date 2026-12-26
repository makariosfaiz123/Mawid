"use client";

import { useTranslations } from "next-intl";
import type { ComponentProps } from "react";
import type { UseFormReturn } from "react-hook-form";
import { Button } from "@/components/ui/button";
import {
  Field,
  FieldDescription,
  FieldError,
  FieldGroup,
  FieldLabel,
} from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { API_BASE_URL } from "@/lib/env";
import type { Details, DetailsField } from "./details-schema";

type FormErrorKey = Parameters<
  ReturnType<typeof useTranslations<"booking.formErrors">>
>[0];

export function DetailsForm({
  form,
  businessName,
  onSubmit,
}: {
  form: UseFormReturn<Details>;
  businessName: string;
  onSubmit: (details: Details) => void;
}) {
  const t = useTranslations("booking.form");
  const tErrors = useTranslations("booking.formErrors");
  const { errors } = form.formState;

  /** Everything a control needs to be tied to its label, hint and error. */
  const control = (name: DetailsField): ComponentProps<"input"> => ({
    ...form.register(name),
    id: `details-${name}`,
    "aria-invalid": !!errors[name],
    "aria-describedby": errors[name]
      ? `details-${name}-error`
      : name === "name"
        ? undefined
        : `details-${name}-hint`,
  });

  const message = (name: DetailsField) => {
    const error = errors[name];
    return error ? (
      <FieldError id={`details-${name}-error`}>
        {tErrors(error.message as FormErrorKey)}
      </FieldError>
    ) : null;
  };

  // Phone numbers and emails read left to right in both languages, but line up with the other fields.
  const leftToRight = { dir: "ltr", className: "rtl:text-end" } as const;

  return (
    <form
      noValidate
      onSubmit={form.handleSubmit(onSubmit)}
      className="rounded-3xl bg-card p-5 shadow-card sm:p-7"
    >
      <FieldGroup>
        <Field data-invalid={!!errors.name}>
          <FieldLabel htmlFor="details-name">{t("name")}</FieldLabel>
          <Input {...control("name")} autoComplete="name" />
          {message("name")}
        </Field>
        <Field data-invalid={!!errors.phone}>
          <FieldLabel htmlFor="details-phone">{t("phone")}</FieldLabel>
          <Input
            {...control("phone")}
            {...leftToRight}
            type="tel"
            inputMode="tel"
            autoComplete="tel"
          />
          {message("phone") ?? (
            <FieldDescription id="details-phone-hint">
              {t("phoneHint")}
            </FieldDescription>
          )}
        </Field>
        <Field data-invalid={!!errors.email}>
          <FieldLabel htmlFor="details-email">{t("email")}</FieldLabel>
          <Input
            {...control("email")}
            {...leftToRight}
            type="email"
            inputMode="email"
            autoComplete="email"
          />
          {message("email") ?? (
            <FieldDescription id="details-email-hint">
              {t("emailHint")}
            </FieldDescription>
          )}
        </Field>
        <Field data-invalid={!!errors.notes}>
          <FieldLabel htmlFor="details-notes">{t("notes")}</FieldLabel>
          <Textarea
            {...form.register("notes")}
            id="details-notes"
            aria-invalid={!!errors.notes}
            aria-describedby={
              errors.notes ? "details-notes-error" : "details-notes-hint"
            }
          />
          {message("notes") ?? (
            <FieldDescription id="details-notes-hint">
              {t("notesHint", { business: businessName })}
            </FieldDescription>
          )}
        </Field>
        <p className="text-sm text-muted-foreground">
          {t.rich("consent", {
            business: businessName,
            link: (chunks) => (
              <a
                href={`${API_BASE_URL}/privacy`}
                target="_blank"
                rel="noreferrer"
                className="text-primary underline underline-offset-4"
              >
                {chunks}
              </a>
            ),
          })}
        </p>
        <Button type="submit" size="lg" className="sm:self-start">
          {t("next")}
        </Button>
      </FieldGroup>
    </form>
  );
}
