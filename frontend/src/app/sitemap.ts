import type { MetadataRoute } from "next";
import { routing } from "@/i18n/routing";
import { SITE_URL } from "@/lib/env";
import { DEMO_SLUG, languagesOf } from "@/lib/seo";

/** Shops share their own links; the API deliberately has no public list of them. */
export default function sitemap(): MetadataRoute.Sitemap {
  return ["", `/b/${DEMO_SLUG}`].flatMap((path) =>
    routing.locales.map((locale) => ({
      url: `${SITE_URL}/${locale}${path}`,
      alternates: { languages: languagesOf(path) },
    })),
  );
}
