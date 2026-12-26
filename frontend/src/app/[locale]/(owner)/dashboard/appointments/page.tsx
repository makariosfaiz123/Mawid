import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { AppointmentsPage } from "@/features/appointments/appointments-page";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/dashboard/appointments">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "owner.shell",
  });
  return { title: t("appointments") };
}

export default async function Page({ params }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  return <AppointmentsPage />;
}
