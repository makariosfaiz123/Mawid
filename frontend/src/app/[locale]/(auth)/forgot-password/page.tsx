import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { AuthCard } from "@/features/auth/auth-card";
import { AuthLink } from "@/features/auth/auth-link";
import { ForgotForm } from "@/features/auth/forgot-form";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/forgot-password">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return { title: t("forgotPassword"), robots: { index: false } };
}

export default async function ForgotPasswordPage({ params }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  const t = await getTranslations("auth");

  return (
    <AuthCard
      title={t("forgot.title")}
      text={t("forgot.text")}
      footer={<AuthLink href="/login">{t("backToLogin")}</AuthLink>}
    >
      <ForgotForm />
    </AuthCard>
  );
}
