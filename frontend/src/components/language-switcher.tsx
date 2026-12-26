"use client";

import { useLocale, useTranslations } from "next-intl";
import { usePathname } from "@/i18n/navigation";

export function LanguageSwitcher() {
  const t = useTranslations("common");
  const other = useLocale() === "ar" ? "en" : "ar";
  const pathname = usePathname();

  // A full page load, so the text direction, font and language change together. The query and the fragment are kept:
  // the fragment of a manage link holds its token and is only known to the browser.
  return (
    <a
      href={`/${other}${pathname === "/" ? "" : pathname}`}
      lang={other}
      hrefLang={other}
      aria-label={t("switchLanguageLabel")}
      onClick={(event) => {
        event.currentTarget.search = window.location.search;
        event.currentTarget.hash = window.location.hash;
      }}
      className="flex h-11 items-center rounded-lg px-3 text-sm font-medium outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50"
    >
      {t("switchLanguage")}
    </a>
  );
}
