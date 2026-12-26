import type { Metadata } from "next";
import { routing, type Locale } from "@/i18n/routing";
import type { ShopColour } from "@/features/street/colours";
import { SITE_URL } from "./env";

/** The shop the site shows to people who want to try it. */
export const DEMO_SLUG = "demo-salon";

/** The same page in every language, with Arabic for everyone else. */
export const languagesOf = (path: string) => ({
  ...Object.fromEntries(
    routing.locales.map((locale) => [locale, `${SITE_URL}/${locale}${path}`]),
  ),
  "x-default": `${SITE_URL}/${routing.defaultLocale}${path}`,
});

/** What search engines and chat apps show for a page people share. */
export function shareable({
  locale,
  path,
  title,
  description,
  image,
}: {
  locale: Locale;
  /** Without the language, such as `/b/demo-salon`. */
  path: string;
  title: string | { absolute: string };
  description: string;
  image: ShopColour;
}): Metadata {
  const url = `/${locale}${path}`;
  const plainTitle = typeof title === "string" ? title : title.absolute;
  return {
    title,
    description,
    alternates: { canonical: url, languages: languagesOf(path) },
    openGraph: {
      type: "website",
      siteName: locale === "ar" ? "موعد" : "Mawid",
      locale: locale === "ar" ? "ar_EG" : "en_GB",
      url,
      title: plainTitle,
      description,
      images: [
        { url: `/og/${image}.jpg`, width: 1200, height: 630, alt: plainTitle },
      ],
    },
    twitter: { card: "summary_large_image" },
  };
}
