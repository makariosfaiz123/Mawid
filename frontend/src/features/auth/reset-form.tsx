"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { FormAlert } from "@/components/form-alert";
import { PasswordField, showServerErrors } from "@/components/form-fields";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";
import { FieldGroup } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import { useErrorMessage } from "@/hooks/use-error-message";
import { useHashToken } from "@/hooks/use-hash-token";
import { Link, useRouter } from "@/i18n/navigation";
import { apiClient } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { complete } from "@/lib/session/client";
import { resetSchema, type ResetValues } from "./schemas";

export function ResetForm() {
  const t = useTranslations("auth");
  const token = useHashToken();
  const router = useRouter();
  const errorMessage = useErrorMessage();
  const form = useForm<ResetValues>({
    resolver: zodResolver(resetSchema),
    defaultValues: { newPassword: "" },
  });

  const reset = useMutation({
    mutationFn: ({ newPassword }: ResetValues) =>
      complete(
        apiClient.POST("/api/v1/auth/reset-password", {
          body: { token, newPassword },
        }),
      ),
    networkMode: "always",
    onSuccess: () => router.replace("/login?reset=1"),
    onError: (error) => showServerErrors(form, error, ["newPassword"]),
  });

  if (token === null) return <Skeleton className="h-40 rounded-2xl" />;

  const isDead =
    token === "" ||
    (reset.error instanceof ApiError &&
      reset.error.code === "reset_token_invalid");
  if (isDead) {
    return (
      <div className="flex flex-col gap-5">
        <FormAlert>{t("reset.invalid")}</FormAlert>
        <Button asChild size="lg" variant="sun">
          <Link href="/forgot-password">{t("reset.askAgain")}</Link>
        </Button>
      </div>
    );
  }

  return (
    <form
      noValidate
      onSubmit={form.handleSubmit((values) => reset.mutate(values))}
    >
      <FieldGroup>
        {reset.isError && <FormAlert>{errorMessage(reset.error)}</FormAlert>}
        <PasswordField
          {...form.register("newPassword")}
          id="reset-password"
          label={t("newPassword")}
          hint={t("passwordHint")}
          error={form.formState.errors.newPassword?.message}
          autoComplete="new-password"
        />
        <SubmitButton
          size="lg"
          variant="sun"
          pending={reset.isPending || reset.isSuccess}
          pendingLabel={t("reset.pending")}
        >
          {t("reset.submit")}
        </SubmitButton>
      </FieldGroup>
    </form>
  );
}
