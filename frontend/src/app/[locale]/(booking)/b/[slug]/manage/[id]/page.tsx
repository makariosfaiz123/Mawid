import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { ManageAppointment } from "@/features/manage/manage-appointment";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/b/[slug]/manage/[id]">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return { title: t("manage"), robots: { index: false, follow: false } };
}

/** The token sits after the `#`, which browsers never send, so everything about the booking is loaded by the browser. */
export default async function ManagePage({ params }: Props) {
  const { locale, slug, id } = await params;
  setRequestLocale(locale as Locale);

  return <ManageAppointment slug={slug} id={id} />;
}
