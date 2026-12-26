"use client";

import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { useSearchParams } from "next/navigation";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { BrandLink } from "@/components/brand-link";
import { FormAlert } from "@/components/form-alert";
import { TextField, showServerErrors } from "@/components/form-fields";
import { LanguageSwitcher } from "@/components/language-switcher";
import { SubmitButton } from "@/components/submit-button";
import { ThemeToggle } from "@/components/theme-toggle";
import {
  Field,
  FieldDescription,
  FieldError,
  FieldGroup,
  FieldLabel,
} from "@/components/ui/field";
import { nameRule } from "@/features/auth/schemas";
import { useErrorMessage } from "@/hooks/use-error-message";
import { useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/errors";
import { businessQuery, createBusiness, meQuery } from "@/lib/api/owner";
import { AddressInput } from "./address-input";
import { LogoutButton } from "./logout-button";
import { ShopFacade } from "./shop-facade";
import { toSlug } from "./slug";
import { useSlugStatus } from "./use-slug-status";

const schema = z.object({
  name: nameRule,
  phone: z.string().trim().max(20, "serverRejected"),
  address: z.string().trim().max(200, "serverRejected"),
});
type Values = z.infer<typeof schema>;

/** First visit: name the shop, choose its address, and see its sign go up while typing. */
export function Onboarding() {
  const t = useTranslations("owner.onboarding");
  const tSlug = useTranslations("owner.slug");
  const errorMessage = useErrorMessage();
  const queryClient = useQueryClient();
  const router = useRouter();
  const wished = toSlug(useSearchParams().get("address") ?? "");
  const [typedSlug, setTypedSlug] = useState<string | null>(wished || null);
  const [asked, setAsked] = useState(false);

  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { name: "", phone: "", address: "" },
  });
  const { errors } = form.formState;
  const name = useWatch({ control: form.control, name: "name" });

  // A Latin name suggests its own address until the owner writes one.
  const slug = typedSlug ?? toSlug(name).replace(/-$/, "");
  const status = useSlugStatus(slug);

  const create = useMutation({
    mutationFn: createBusiness,
    networkMode: "always",
    onSuccess: (business) => {
      queryClient.setQueryData(businessQuery.queryKey, business);
      queryClient.setQueryData(
        meQuery.queryKey,
        (me) => me && { ...me, hasBusiness: true, business },
      );
      router.replace("/dashboard");
    },
    onError: (error) => {
      if (!(error instanceof ApiError)) return;
      if (error.code === "business_already_exists") {
        // Another tab, or an answer that was lost on the way, already created it.
        queryClient.invalidateQueries({ queryKey: meQuery.queryKey });
      } else if (error.code === "slug_taken") {
        queryClient.setQueryData(["slug", slug], true);
      } else {
        showServerErrors(form, error, ["name", "phone", "address"]);
      }
    },
  });

  const slugFails =
    status === "taken" ||
    status === "slugFormat" ||
    status === "slugReserved" ||
    (asked && status === "empty");
  const submit = form.handleSubmit((values) => {
    setAsked(true);
    if (status === "free" || status === "unknown") {
      create.mutate({
        name: values.name,
        slug,
        phone: values.phone || null,
        address: values.address || null,
      });
    } else {
      document.getElementById("shop-slug")?.focus();
    }
  });

  return (
    <div className="shop-sky flex flex-1 flex-col">
      <header className="mx-auto flex h-16 w-full max-w-6xl items-center justify-between px-4 sm:px-6">
        <BrandLink />
        <div className="-me-3 flex items-center">
          <ThemeToggle />
          <LanguageSwitcher />
          <LogoutButton />
        </div>
      </header>
      <main
        id="content"
        className="mx-auto grid w-full max-w-6xl flex-1 items-center gap-8 px-4 pt-4 pb-16 sm:px-6 lg:grid-cols-[1.1fr_1fr] lg:gap-14"
      >
        <form
          noValidate
          onSubmit={submit}
          className="settle rounded-3xl bg-card p-6 shadow-card sm:p-9"
        >
          <h1 className="text-3xl font-bold sm:text-4xl">{t("title")}</h1>
          <p className="mt-2 mb-7 text-muted-foreground">{t("text")}</p>
          <FieldGroup>
            {create.isError &&
              !(
                create.error instanceof ApiError &&
                create.error.code === "slug_taken"
              ) && <FormAlert>{errorMessage(create.error)}</FormAlert>}
            <TextField
              {...form.register("name")}
              id="shop-name"
              label={t("name")}
              error={errors.name?.message}
              maxLength={100}
              autoComplete="organization"
            />
            <Field data-invalid={slugFails}>
              <FieldLabel htmlFor="shop-slug">{t("slug")}</FieldLabel>
              <AddressInput
                id="shop-slug"
                value={slug}
                onChange={setTypedSlug}
                status={status}
                placeholder="my-salon"
                aria-invalid={slugFails}
                aria-describedby="shop-slug-note"
              />
              <div role="status">
                {slugFails ? (
                  <FieldError id="shop-slug-note" role={undefined}>
                    {tSlug(status === "empty" ? "slugFormat" : status)}
                  </FieldError>
                ) : (
                  <FieldDescription id="shop-slug-note">
                    {status === "empty" ? t("slugHint") : tSlug(status)}{" "}
                    {status === "free" && t("slugFinal")}
                  </FieldDescription>
                )}
              </div>
            </Field>
            <TextField
              {...form.register("phone")}
              id="shop-phone"
              label={t("phone")}
              hint={t("phoneHint")}
              error={errors.phone?.message}
              ltr
              type="tel"
              inputMode="tel"
              maxLength={20}
              autoComplete="tel"
            />
            <TextField
              {...form.register("address")}
              id="shop-address"
              label={t("address")}
              error={errors.address?.message}
              maxLength={200}
              autoComplete="street-address"
            />
            <SubmitButton
              size="lg"
              variant="sun"
              pending={create.isPending || create.isSuccess}
              pendingLabel={t("pending")}
            >
              {t("submit")}
            </SubmitButton>
          </FieldGroup>
        </form>
        <div aria-hidden className="max-lg:order-first">
          <ShopFacade
            name={name.trim() || t("yourShop")}
            slug={slug || "a"}
            opened={0}
            status={t("notOpenYet")}
            className="shadow-card"
          />
        </div>
      </main>
    </div>
  );
}
