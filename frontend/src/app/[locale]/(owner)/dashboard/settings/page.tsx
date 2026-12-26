import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { SettingsPage } from "@/features/owner/settings-page";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/dashboard/settings">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "owner.shell",
  });
  return { title: t("settings") };
}

export default async function Page({ params }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  return <SettingsPage />;
}
