import type { Metadata, Viewport } from "next";
import { NextIntlClientProvider, hasLocale } from "next-intl";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { Alexandria, IBM_Plex_Sans_Arabic } from "next/font/google";
import { notFound } from "next/navigation";
import { Providers } from "@/components/providers";
import { directionOf, routing } from "@/i18n/routing";
import { SITE_URL } from "@/lib/env";
import { themeScript } from "@/lib/theme";
import "../globals.css";

// Both families draw their Arabic and Latin letters together, so the two languages look like one brand.
const alexandria = Alexandria({
  subsets: ["arabic", "latin"],
  variable: "--font-alexandria",
});
const plex = IBM_Plex_Sans_Arabic({
  subsets: ["arabic", "latin"],
  weight: ["400", "500", "600", "700"],
  variable: "--font-plex",
});

export const viewport: Viewport = {
  themeColor: "#c9eafb",
};

export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

export async function generateMetadata({
  params,
}: LayoutProps<"/[locale]">): Promise<Metadata> {
  const { locale } = await params;
  if (!hasLocale(routing.locales, locale)) {
    return { metadataBase: new URL(SITE_URL) };
  }
  const t = await getTranslations({ locale });
  return {
    metadataBase: new URL(SITE_URL),
    title: {
      default: t("metadata.title"),
      template: `%s | ${t("common.brand")}`,
    },
    description: t("metadata.description"),
  };
}

export default async function LocaleLayout({
  children,
  params,
}: LayoutProps<"/[locale]">) {
  const { locale } = await params;
  if (!hasLocale(routing.locales, locale)) {
    notFound();
  }
  setRequestLocale(locale);
  const t = await getTranslations("common");
  const direction = directionOf(locale);

  return (
    <html
      lang={locale}
      dir={direction}
      className={`${alexandria.variable} ${plex.variable}`}
      suppressHydrationWarning
    >
      <head>
        <script dangerouslySetInnerHTML={{ __html: themeScript }} />
      </head>
      <body>
        <NextIntlClientProvider>
          <Providers direction={direction}>
            <a
              href="#content"
              className="sr-only z-70 rounded-lg bg-background px-4 py-3 text-foreground focus:not-sr-only focus:absolute focus:start-4 focus:top-4"
            >
              {t("skipToContent")}
            </a>
            {children}
          </Providers>
        </NextIntlClientProvider>
      </body>
    </html>
  );
}
