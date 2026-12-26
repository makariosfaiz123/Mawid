import { useTranslations } from "next-intl";
import { setRequestLocale } from "next-intl/server";
import { use } from "react";
import { BrandLink } from "@/components/brand-link";
import { LanguageSwitcher } from "@/components/language-switcher";
import { ThemeToggle } from "@/components/theme-toggle";
import { AuthScene } from "@/features/auth/auth-scene";
import type { Locale } from "@/i18n/routing";

export default function AuthLayout({
  children,
  params,
}: LayoutProps<"/[locale]">) {
  const { locale } = use(params);
  setRequestLocale(locale as Locale);
  const t = useTranslations("landing.signs");

  return (
    <>
      <header className="bg-[#a9dcf7] dark:bg-[#111b47]">
        <div className="mx-auto flex h-16 w-full max-w-6xl items-center justify-between px-4 sm:px-6">
          <BrandLink />
          <div className="-me-3 flex items-center gap-1">
            <ThemeToggle />
            <LanguageSwitcher />
          </div>
        </div>
      </header>
      <AuthScene
        signs={{
          salons: t("salons"),
          clinics: t("clinics"),
          tutoring: t("tutoring"),
          courts: t("courts"),
        }}
      >
        {children}
      </AuthScene>
    </>
  );
}
