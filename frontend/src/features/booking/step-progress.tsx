"use client";

import { useLocale, useTranslations } from "next-intl";
import { formatNumber } from "@/lib/format";
import { cn } from "@/lib/utils";
import { STEPS, type Step } from "./steps";

export function StepProgress({
  current,
  furthest,
  onGoTo,
}: {
  current: Step;
  furthest: Step;
  onGoTo: (step: Step) => void;
}) {
  const t = useTranslations("booking");
  const locale = useLocale();
  const currentIndex = STEPS.indexOf(current);
  const furthestIndex = STEPS.indexOf(furthest);

  return (
    <nav aria-label={t("stepsLabel")}>
      <p className="text-sm text-muted-foreground sm:hidden">
        {t("progress", {
          current: formatNumber(currentIndex + 1, locale),
          total: formatNumber(STEPS.length, locale),
        })}
      </p>
      <ol className="-mb-3 grid grid-cols-5 gap-1.5 sm:mb-0 sm:gap-2">
        {STEPS.map((step, index) => {
          const reachable = index <= furthestIndex && index !== currentIndex;
          return (
            <li key={step}>
              <button
                type="button"
                disabled={!reachable}
                aria-current={index === currentIndex ? "step" : undefined}
                onClick={() => onGoTo(step)}
                className={cn(
                  "group flex w-full flex-col gap-2 rounded-md py-1.5 text-start text-sm outline-none focus-visible:ring-3 focus-visible:ring-ring/50 max-sm:h-11 max-sm:justify-center max-sm:py-0",
                  index === currentIndex
                    ? "font-semibold text-foreground"
                    : "text-muted-foreground",
                  reachable && "hover:text-foreground",
                )}
              >
                <span
                  className={cn(
                    "relative h-2 rounded-full bg-border transition-colors duration-300",
                    index <= currentIndex && "bg-primary",
                    index === currentIndex &&
                      "after:absolute after:end-0 after:top-1/2 after:size-5 after:-translate-y-1/2 after:rounded-full after:border-3 after:border-background after:bg-sun",
                  )}
                />
                <span className="max-sm:sr-only">{t(`steps.${step}`)}</span>
              </button>
            </li>
          );
        })}
      </ol>
    </nav>
  );
}
