"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { FormAlert } from "@/components/form-alert";
import {
  PasswordField,
  TextField,
  showServerErrors,
} from "@/components/form-fields";
import { SubmitButton } from "@/components/submit-button";
import { FieldGroup } from "@/components/ui/field";
import { useErrorMessage } from "@/hooks/use-error-message";
import { Link } from "@/i18n/navigation";
import { signIn } from "@/lib/session/client";
import { leaveTo } from "@/lib/session/leave";
import { useOpenShops } from "./auth-scene";
import { loginSchema, type LoginValues } from "./schemas";

export function LoginForm({
  next,
  notice,
}: {
  next: string;
  notice?: "ended" | "reset";
}) {
  const t = useTranslations("auth");
  const errorMessage = useErrorMessage();
  const openShops = useOpenShops();
  const form = useForm<LoginValues>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: "", password: "" },
  });
  const { errors } = form.formState;

  const login = useMutation({
    mutationFn: signIn,
    networkMode: "always",
    onSuccess: () => {
      openShops();
      leaveTo(next);
    },
    onError: (error) => showServerErrors(form, error, ["email", "password"]),
  });

  return (
    <form
      noValidate
      onSubmit={form.handleSubmit((values) => login.mutate(values))}
    >
      <FieldGroup>
        {notice && !login.isError && (
          <FormAlert tone="info">{t(`login.${notice}`)}</FormAlert>
        )}
        {login.isError && <FormAlert>{errorMessage(login.error)}</FormAlert>}
        <TextField
          {...form.register("email")}
          id="login-email"
          label={t("email")}
          error={errors.email?.message}
          ltr
          type="email"
          inputMode="email"
          autoComplete="username"
        />
        <PasswordField
          {...form.register("password")}
          id="login-password"
          label={t("password")}
          error={errors.password?.message}
          autoComplete="current-password"
        />
        <Link
          href="/forgot-password"
          className="-my-2 inline-flex min-h-11 items-center self-start text-primary underline-offset-4 hover:underline"
        >
          {t("login.forgot")}
        </Link>
        <SubmitButton
          size="lg"
          variant="sun"
          pending={login.isPending || login.isSuccess}
          pendingLabel={t("login.pending")}
        >
          {t("login.submit")}
        </SubmitButton>
      </FieldGroup>
    </form>
  );
}
