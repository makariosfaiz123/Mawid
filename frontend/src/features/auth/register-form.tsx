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
import { signUp } from "@/lib/session/client";
import { leaveTo } from "@/lib/session/leave";
import { useOpenShops } from "./auth-scene";
import { registerSchema, type RegisterValues } from "./schemas";

export function RegisterForm({ address }: { address: string }) {
  const t = useTranslations("auth");
  const errorMessage = useErrorMessage();
  const openShops = useOpenShops();
  const form = useForm<RegisterValues>({
    resolver: zodResolver(registerSchema),
    defaultValues: { fullName: "", email: "", password: "" },
  });
  const { errors } = form.formState;

  const register = useMutation({
    mutationFn: signUp,
    networkMode: "always",
    onSuccess: () => {
      openShops();
      leaveTo(address ? `/dashboard?address=${address}` : "/dashboard");
    },
    onError: (error) =>
      showServerErrors(form, error, ["fullName", "email", "password"]),
  });

  return (
    <form
      noValidate
      onSubmit={form.handleSubmit((values) => register.mutate(values))}
    >
      <FieldGroup>
        {register.isError && (
          <FormAlert>{errorMessage(register.error)}</FormAlert>
        )}
        <TextField
          {...form.register("fullName")}
          id="register-name"
          label={t("fullName")}
          error={errors.fullName?.message}
          autoComplete="name"
        />
        <TextField
          {...form.register("email")}
          id="register-email"
          label={t("email")}
          error={errors.email?.message}
          ltr
          type="email"
          inputMode="email"
          autoComplete="username"
        />
        <PasswordField
          {...form.register("password")}
          id="register-password"
          label={t("password")}
          hint={t("passwordHint")}
          error={errors.password?.message}
          autoComplete="new-password"
        />
        <SubmitButton
          size="lg"
          variant="sun"
          pending={register.isPending || register.isSuccess}
          pendingLabel={t("register.pending")}
        >
          {t("register.submit")}
        </SubmitButton>
      </FieldGroup>
    </form>
  );
}
