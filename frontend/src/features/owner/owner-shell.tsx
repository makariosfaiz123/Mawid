"use client";

import { useQuery } from "@tanstack/react-query";
import {
  CalendarDaysIcon,
  ExternalLinkIcon,
  QrCodeIcon,
  Settings2Icon,
  StoreIcon,
  TagsIcon,
  UsersIcon,
} from "lucide-react";
import { useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { Toaster } from "sonner";
import { AwningEdge } from "@/components/awning-edge";
import { BrandLink } from "@/components/brand-link";
import { LanguageSwitcher } from "@/components/language-switcher";
import { LoadFailed } from "@/components/load-failed";
import { ThemeToggle } from "@/components/theme-toggle";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useOwnerUpdates } from "@/features/appointments/use-owner-updates";
import { shopColours } from "@/features/street/colours";
import { useDark } from "@/hooks/use-dark";
import { Link, usePathname } from "@/i18n/navigation";
import { meQuery } from "@/lib/api/owner";
import { cn } from "@/lib/utils";
import { CopyLink } from "./copy-link";
import { LogoutButton } from "./logout-button";
import { Onboarding } from "./onboarding";
import { OwnerContext, useOwner } from "./owner-context";

const PAGES = [
  { key: "home", href: "/dashboard", icon: StoreIcon },
  {
    key: "appointments",
    href: "/dashboard/appointments",
    icon: CalendarDaysIcon,
  },
  { key: "services", href: "/dashboard/services", icon: TagsIcon },
  { key: "staff", href: "/dashboard/staff", icon: UsersIcon },
  { key: "share", href: "/dashboard/share", icon: QrCodeIcon },
  { key: "settings", href: "/dashboard/settings", icon: Settings2Icon },
] as const;

/** Five fit under a thumb. Sharing stays one tap away on the home page. */
const PHONE_PAGES = PAGES.filter(({ key }) => key !== "share");

function useIsCurrent() {
  const pathname = usePathname();
  return (href: string) =>
    href === "/dashboard" ? pathname === href : pathname.startsWith(href);
}

function Sidebar() {
  const t = useTranslations("owner.shell");
  const { user, business } = useOwner();
  const isCurrent = useIsCurrent();

  return (
    <aside className="sticky top-0 hidden h-dvh w-64 shrink-0 flex-col bg-[#1b2d5e] text-white lg:flex dark:bg-[#141f4a]">
      <AwningEdge
        color={shopColours(business.slug).awning}
        className="h-9 shrink-0"
      />
      <div className="flex min-h-0 flex-1 flex-col overflow-y-auto p-4">
        <p className="px-3 pt-3 pb-6 font-heading text-lg leading-snug font-bold wrap-anywhere">
          <bdi>{business.name}</bdi>
        </p>
        <nav aria-label={t("label")}>
          <ul className="flex flex-col gap-1">
            {PAGES.map(({ key, href, icon: Icon }) => (
              <li key={key}>
                <Link
                  href={href}
                  aria-current={isCurrent(href) ? "page" : undefined}
                  className={cn(
                    "flex h-12 items-center gap-3 rounded-xl px-3 font-medium transition-colors outline-none focus-visible:ring-3 focus-visible:ring-white/60",
                    isCurrent(href)
                      ? "bg-[#ffbe3d] font-semibold text-[#1b2d5e]"
                      : "text-[#d5dcf8] hover:bg-white/10 hover:text-white",
                  )}
                >
                  <Icon aria-hidden className="size-5" />
                  {t(key)}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
        <div className="mt-auto px-3 pt-6 text-sm">
          <p className="font-semibold">
            <bdi>{user.fullName}</bdi>
          </p>
          <p className="truncate text-[#b9c5ec]" title={user.email}>
            <bdi>{user.email}</bdi>
          </p>
        </div>
      </div>
    </aside>
  );
}

function BottomNav() {
  const t = useTranslations("owner.shell");
  const isCurrent = useIsCurrent();
  return (
    <nav
      aria-label={t("label")}
      className="fixed inset-x-0 bottom-0 z-40 border-t bg-card pb-[env(safe-area-inset-bottom)] lg:hidden"
    >
      <ul className="mx-auto grid max-w-lg grid-cols-5">
        {PHONE_PAGES.map(({ key, href, icon: Icon }) => (
          <li key={key}>
            <Link
              href={href}
              aria-current={isCurrent(href) ? "page" : undefined}
              className={cn(
                "flex h-16 flex-col items-center justify-center gap-1 text-xs outline-none focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:ring-inset",
                isCurrent(href)
                  ? "font-semibold text-foreground"
                  : "text-muted-foreground",
              )}
            >
              <span
                className={cn(
                  "flex h-7 w-12 items-center justify-center rounded-full transition-colors",
                  isCurrent(href) && "bg-sun text-sun-foreground",
                )}
              >
                <Icon aria-hidden className="size-5" />
              </span>
              {t(key)}
            </Link>
          </li>
        ))}
      </ul>
    </nav>
  );
}

function ShellSkeleton() {
  const t = useTranslations("common");
  return (
    <main
      id="content"
      aria-busy
      className="mx-auto flex w-full max-w-5xl flex-1 flex-col gap-5 px-4 py-10 sm:px-8"
    >
      <span className="sr-only">{t("loading")}</span>
      <Skeleton className="h-10 w-64 max-w-full" />
      <Skeleton className="h-5 w-80 max-w-full" />
      <div className="mt-4 grid gap-5 lg:grid-cols-2">
        <Skeleton className="h-72 rounded-3xl" />
        <Skeleton className="h-72 rounded-3xl" />
      </div>
    </main>
  );
}

/** Listens for bookings on every page of the dashboard. */
function LiveUpdates() {
  useOwnerUpdates();
  return null;
}

/** Everything around the owner's pages. Someone without a business yet creates it here first. */
export function OwnerShell({ children }: { children: ReactNode }) {
  const t = useTranslations("owner.shell");
  const me = useQuery(meQuery);
  const dark = useDark();
  const { user, business } = me.data ?? {};

  if (!user) {
    return me.isError ? (
      <main
        id="content"
        className="shop-sky flex flex-1 items-center justify-center px-4 py-16"
      >
        <div className="flex w-full max-w-md flex-col gap-6 rounded-3xl bg-card p-6 shadow-card sm:p-8">
          <BrandLink className="self-start" />
          <LoadFailed error={me.error} onRetry={() => me.refetch()} />
        </div>
      </main>
    ) : (
      <ShellSkeleton />
    );
  }
  if (!business) return <Onboarding />;

  return (
    <OwnerContext value={{ user, business }}>
      <LiveUpdates />
      <div className="flex flex-1 items-stretch">
        <Sidebar />
        <div className="flex min-w-0 flex-1 flex-col pb-16 lg:pb-0">
          <header className="flex h-16 items-center justify-between gap-4 px-4 sm:px-8">
            <BrandLink className="lg:hidden" />
            <div className="hidden min-w-0 items-center gap-2 lg:flex">
              <CopyLink slug={business.slug} className="max-w-md bg-card" />
              <Button asChild variant="ghost">
                <a href={`/b/${business.slug}`} target="_blank">
                  <ExternalLinkIcon aria-hidden className="rtl:-scale-x-100" />
                  {t("viewPage")}
                </a>
              </Button>
            </div>
            <div className="-me-2 flex shrink-0 items-center">
              <ThemeToggle />
              <LanguageSwitcher />
              <LogoutButton />
            </div>
          </header>
          <main
            id="content"
            className="mx-auto w-full max-w-5xl flex-1 px-4 pt-4 pb-16 sm:px-8 lg:pt-8"
          >
            {children}
          </main>
        </div>
      </div>
      <BottomNav />
      <Toaster
        position="top-center"
        theme={dark ? "dark" : "light"}
        toastOptions={{
          style: {
            background: "var(--popover)",
            color: "var(--popover-foreground)",
            borderColor: "var(--border)",
            fontFamily: "inherit",
            fontSize: "1rem",
          },
          actionButtonStyle: {
            height: "2.75rem",
            paddingInline: "1rem",
            background: "var(--sun)",
            color: "var(--sun-foreground)",
            fontSize: "0.95rem",
            fontWeight: 600,
          },
        }}
      />
    </OwnerContext>
  );
}
