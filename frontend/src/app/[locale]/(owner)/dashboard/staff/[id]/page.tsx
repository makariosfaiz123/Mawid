import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { StaffDetails } from "@/features/owner/staff-details";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/dashboard/staff/[id]">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "owner.shell",
  });
  return { title: t("staff") };
}

export default async function Page({ params }: Props) {
  const { locale, id } = await params;
  setRequestLocale(locale as Locale);
  return <StaffDetails key={id} id={id} />;
}
