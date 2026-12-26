"use client";

import { useTranslations } from "next-intl";
import { useState, type FormEvent } from "react";
import { Button } from "@/components/ui/button";
import { AddressInput } from "@/features/owner/address-input";
import { useSlugStatus } from "@/features/owner/use-slug-status";
import { useRouter } from "@/i18n/navigation";

/** Pick the page's address right on the home page and carry it into the sign-up. */
export function ClaimAddress() {
  const t = useTranslations("landing.start");
  const tSlug = useTranslations("owner.slug");
  const router = useRouter();
  const [slug, setSlug] = useState("");
  const status = useSlugStatus(slug);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (status === "free" || status === "unknown" || status === "empty") {
      router.push(slug ? `/register?address=${slug}` : "/register");
    }
  };

  return (
    <form onSubmit={submit} noValidate>
      <label htmlFor="claim" className="font-semibold">
        {t("label")}
      </label>
      <div className="mt-3 flex flex-col gap-3 sm:flex-row">
        <AddressInput
          id="claim"
          value={slug}
          onChange={setSlug}
          status={status}
          placeholder={t("placeholder")}
          aria-describedby="claim-status"
          className="h-16 rounded-2xl border-2 text-lg sm:flex-1"
        />
        <Button type="submit" size="lg" variant="sun" className="h-16 px-8">
          {t("submit")}
        </Button>
      </div>
      <p
        id="claim-status"
        role="status"
        className="mt-3 min-h-7 text-muted-foreground"
      >
        {status === "empty" ? t("hint") : tSlug(status)}
      </p>
    </form>
  );
}
