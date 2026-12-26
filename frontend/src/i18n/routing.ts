import { defineRouting } from "next-intl/routing";

export const routing = defineRouting({
  locales: ["ar", "en"],
  defaultLocale: "ar",
  localePrefix: "always",
  // Arabic is the product's default for everyone; the language switcher changes it.
  localeDetection: false,
  // The pages people share name their other language themselves, in lib/seo.ts.
  alternateLinks: false,
});

export type Locale = (typeof routing.locales)[number];

export const directionOf = (locale: Locale) =>
  locale === "ar" ? "rtl" : "ltr";
