import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { AuthCard } from "@/features/auth/auth-card";
import { AuthLink } from "@/features/auth/auth-link";
import { ResetForm } from "@/features/auth/reset-form";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/reset-password">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return { title: t("resetPassword"), robots: { index: false } };
}

export default async function ResetPasswordPage({ params }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  const t = await getTranslations("auth");

  return (
    <AuthCard
      title={t("reset.title")}
      footer={<AuthLink href="/login">{t("backToLogin")}</AuthLink>}
    >
      <ResetForm />
    </AuthCard>
  );
}
