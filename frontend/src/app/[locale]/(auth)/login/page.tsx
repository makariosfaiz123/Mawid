import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { AuthCard } from "@/features/auth/auth-card";
import { AuthLink } from "@/features/auth/auth-link";
import { LoginForm } from "@/features/auth/login-form";
import type { Locale } from "@/i18n/routing";
import { safeNext } from "@/lib/session/rules";

type Props = PageProps<"/[locale]/login">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return { title: t("login"), robots: { index: false } };
}

export default async function LoginPage({ params, searchParams }: Props) {
  const { locale } = await params;
  setRequestLocale(locale as Locale);
  const t = await getTranslations("auth");
  const query = await searchParams;

  return (
    <AuthCard
      title={t("login.title")}
      footer={t.rich("login.noAccount", {
        link: (chunks) => <AuthLink href="/register">{chunks}</AuthLink>,
      })}
    >
      <LoginForm
        next={safeNext(query.next)}
        notice={query.reset ? "reset" : query.ended ? "ended" : undefined}
      />
    </AuthCard>
  );
}
