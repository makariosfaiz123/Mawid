import type { Metadata } from "next";
import { setRequestLocale } from "next-intl/server";
import { Suspense, use } from "react";
import { OwnerShell } from "@/features/owner/owner-shell";
import type { Locale } from "@/i18n/routing";

export const metadata: Metadata = { robots: { index: false } };

/** The pages hold no data of their own: the browser asks for it with its session, so they can be served as they are. */
export default function DashboardLayout({
  children,
  params,
}: LayoutProps<"/[locale]/dashboard">) {
  const { locale } = use(params);
  setRequestLocale(locale as Locale);
  return (
    <Suspense>
      <OwnerShell>{children}</OwnerShell>
    </Suspense>
  );
}
