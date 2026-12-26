"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { FormAlert } from "@/components/form-alert";
import { TextField, showServerErrors } from "@/components/form-fields";
import { SubmitButton } from "@/components/submit-button";
import { FieldGroup } from "@/components/ui/field";
import { useErrorMessage } from "@/hooks/use-error-message";
import { apiClient } from "@/lib/api/client";
import { complete } from "@/lib/session/client";
import { forgotSchema, type ForgotValues } from "./schemas";

export function ForgotForm() {
  const t = useTranslations("auth");
  const locale = useLocale();
  const errorMessage = useErrorMessage();
  const form = useForm<ForgotValues>({
    resolver: zodResolver(forgotSchema),
    defaultValues: { email: "" },
  });

  const request = useMutation({
    mutationFn: ({ email }: ForgotValues) =>
      complete(
        apiClient.POST("/api/v1/auth/forgot-password", {
          body: { email, language: locale },
        }),
      ),
    networkMode: "always",
    onError: (error) => showServerErrors(form, error, ["email"]),
  });

  // The same answer whether or not the account exists, so this page tells nobody who has one.
  if (request.isSuccess) {
    return (
      <div role="status">
        <FormAlert tone="info">
          {t.rich("forgot.sent", {
            email: () => (
              <bdi className="font-semibold wrap-anywhere">
                {request.variables.email}
              </bdi>
            ),
          })}
        </FormAlert>
      </div>
    );
  }

  return (
    <form
      noValidate
      onSubmit={form.handleSubmit((values) => request.mutate(values))}
    >
      <FieldGroup>
        {request.isError && (
          <FormAlert>{errorMessage(request.error)}</FormAlert>
        )}
        <TextField
          {...form.register("email")}
          id="forgot-email"
          label={t("email")}
          error={form.formState.errors.email?.message}
          ltr
          type="email"
          inputMode="email"
          autoComplete="username"
        />
        <SubmitButton
          size="lg"
          variant="sun"
          pending={request.isPending}
          pendingLabel={t("forgot.pending")}
        >
          {t("forgot.submit")}
        </SubmitButton>
      </FieldGroup>
    </form>
  );
}
