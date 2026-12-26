import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { AuthCard } from "@/features/auth/auth-card";
import { AuthLink } from "@/features/auth/auth-link";
import { RegisterForm } from "@/features/auth/register-form";
import { toSlug } from "@/features/owner/slug";
import type { Locale } from "@/i18n/routing";

type Props = PageProps<"/[locale]/register">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return { title: t("register"), robots: { index: false } };
}

export default async function RegisterPage({ params, searchParams }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  const t = await getTranslations("auth");
  const { address } = await searchParams;

  return (
    <AuthCard
      title={t("register.title")}
      text={t("register.text")}
      footer={t.rich("register.haveAccount", {
        link: (chunks) => <AuthLink href="/login">{chunks}</AuthLink>,
      })}
    >
      <RegisterForm
        address={typeof address === "string" ? toSlug(address) : ""}
      />
    </AuthCard>
  );
}
