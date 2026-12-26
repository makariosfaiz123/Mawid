"use client";

import { CheckIcon, ChevronLeftIcon, ExternalLinkIcon } from "lucide-react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { LoadFailed } from "@/components/load-failed";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { useDuration } from "@/hooks/use-duration";
import { Link } from "@/i18n/navigation";
import { businessQuery } from "@/lib/api/owner";
import { formatNumber, formatPrice } from "@/lib/format";
import { cn } from "@/lib/utils";
import { CopyLink } from "./copy-link";
import { HomeSummary } from "./home-summary";
import { useOwner } from "./owner-context";
import { PageHeading } from "./page-heading";
import { ShopFacade } from "./shop-facade";
import { useShopProgress } from "./use-shop-progress";

const STEPS = ["services", "staff", "hours"] as const;
const MENU_LENGTH = 4;

export function DashboardHome() {
  const t = useTranslations("owner.home");
  const locale = useLocale();
  const duration = useDuration();
  const { user, business } = useOwner();
  const progress = useShopProgress();
  const saved = useQuery(businessQuery);
  const isActive = saved.data?.isActive ?? business.isActive;

  if (progress.isPending) {
    return (
      <div aria-busy className="grid gap-6 lg:grid-cols-2">
        <Skeleton className="h-80 rounded-3xl" />
        <Skeleton className="h-80 rounded-3xl" />
      </div>
    );
  }
  if (progress.error) {
    return <LoadFailed error={progress.error} onRetry={progress.retry} />;
  }

  const isReady = progress.done === STEPS.length;
  const current = STEPS.find((step) => !progress.steps[step]);
  const links = {
    services: "/dashboard/services",
    staff: "/dashboard/staff",
    hours: progress.withoutHours
      ? `/dashboard/staff/${progress.withoutHours.id}`
      : "/dashboard/staff",
  };
  const menu = progress.services.slice(0, MENU_LENGTH);

  return (
    <>
      <PageHeading
        title={
          !isReady
            ? t("setupTitle", {
                count: STEPS.length - progress.done,
                value: formatNumber(STEPS.length - progress.done, locale),
              })
            : isActive
              ? t("openTitle")
              : t("pausedTitle")
        }
        text={
          !isReady
            ? t("setupText", { name: user.fullName.split(" ")[0] })
            : isActive
              ? t("openText")
              : t("pausedText")
        }
      >
        {isReady && isActive && (
          <Button asChild size="lg" variant="sun">
            <Link href="/dashboard/appointments?book=1">{t("newBooking")}</Link>
          </Button>
        )}
      </PageHeading>
      {isReady && saved.data && (
        <HomeSummary timeZone={saved.data.timeZoneId} />
      )}
      <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[1fr_1.05fr] lg:gap-8">
        {isReady ? (
          <section className="flex flex-col gap-4 rounded-3xl bg-card p-5 shadow-card sm:p-7">
            <h2 className="text-xl font-bold">{t("linkTitle")}</h2>
            <p className="text-muted-foreground">{t("linkText")}</p>
            <CopyLink slug={business.slug} />
            <div className="flex flex-wrap gap-3">
              <Button asChild size="lg" variant={isActive ? "default" : "sun"}>
                <Link
                  href={isActive ? "/dashboard/share" : "/dashboard/settings"}
                >
                  {isActive ? t("shareIt") : t("resume")}
                </Link>
              </Button>
              <Button asChild size="lg" variant="outline" className="bg-card">
                <a href={`/b/${business.slug}`} target="_blank">
                  <ExternalLinkIcon aria-hidden className="rtl:-scale-x-100" />
                  {t("viewPage")}
                </a>
              </Button>
            </div>
          </section>
        ) : (
          <ol className="flex flex-col gap-3">
            {STEPS.map((step, index) => {
              const isDone = progress.steps[step];
              const isCurrent = step === current;
              return (
                <li key={step}>
                  <Link
                    href={links[step]}
                    aria-current={isCurrent ? "step" : undefined}
                    className={cn(
                      "flex min-h-22 items-center gap-4 rounded-2xl border-2 border-transparent bg-card px-5 py-4 shadow-card transition-[border-color,translate] duration-200 outline-none hover:-translate-y-0.5 focus-visible:ring-3 focus-visible:ring-ring/50",
                      isCurrent && "border-sun",
                    )}
                  >
                    <span
                      className={cn(
                        "flex size-11 shrink-0 items-center justify-center rounded-full font-heading text-lg font-bold",
                        isDone
                          ? "bg-leaf text-white dark:text-[#10201b]"
                          : isCurrent
                            ? "bg-sun text-sun-foreground"
                            : "bg-muted text-muted-foreground",
                      )}
                    >
                      {isDone ? (
                        <CheckIcon aria-label={t("done")} className="size-5" />
                      ) : (
                        formatNumber(index + 1, locale)
                      )}
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block text-lg font-semibold">
                        {t(`steps.${step}.title`)}
                      </span>
                      <span className="block text-sm text-muted-foreground">
                        {t(`steps.${step}.text`)}
                      </span>
                    </span>
                    <ChevronLeftIcon
                      aria-hidden
                      className="size-5 shrink-0 text-muted-foreground ltr:-scale-x-100"
                    />
                  </Link>
                </li>
              );
            })}
          </ol>
        )}
        <ShopFacade
          name={business.name}
          slug={business.slug}
          opened={
            isReady && isActive ? 1 : (progress.done / STEPS.length) * 0.75
          }
          status={
            isReady && isActive
              ? t("open")
              : isReady
                ? t("paused")
                : t("notOpenYet")
          }
          className="shadow-card"
        >
          {menu.length > 0 && (
            <ul className="divide-y divide-[#dfe7f3]">
              {menu.map((service) => (
                <li
                  key={service.id}
                  className="flex min-h-15 items-center justify-between gap-4 py-2"
                >
                  <span className="min-w-0">
                    <bdi className="block truncate font-semibold">
                      {service.name}
                    </bdi>
                    <span className="text-sm text-[#50618c]">
                      {duration(service.durationMinutes)}
                    </span>
                  </span>
                  <span className="shrink-0 font-heading font-bold">
                    {formatPrice(service.price, locale)}
                  </span>
                </li>
              ))}
            </ul>
          )}
          {progress.services.length > MENU_LENGTH && (
            <p className="pt-2 text-sm text-[#50618c]">
              {t("more", {
                value: formatNumber(
                  progress.services.length - MENU_LENGTH,
                  locale,
                ),
              })}
            </p>
          )}
        </ShopFacade>
      </div>
    </>
  );
}
