"use client";

import { useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

export type DetailRow = {
  key: string;
  label: string;
  value: ReactNode;
  onEdit?: () => void;
};

export function DetailsList({
  rows,
  narrow = false,
}: {
  rows: readonly DetailRow[];
  narrow?: boolean;
}) {
  const t = useTranslations("booking.summary");

  return (
    <dl className="divide-y">
      {rows.map((row) => (
        <div
          key={row.key}
          className="flex min-h-12 items-center gap-3 py-2 first:pt-0 last:pb-0"
        >
          <div
            className={cn(
              "min-w-0 flex-1 sm:grid sm:gap-3",
              narrow
                ? "sm:grid-cols-[4rem_minmax(0,1fr)]"
                : "sm:grid-cols-[8rem_minmax(0,1fr)]",
            )}
          >
            <dt className="text-sm text-muted-foreground sm:text-base">
              {row.label}
            </dt>
            <dd className="font-medium wrap-anywhere">{row.value}</dd>
          </div>
          {row.onEdit && (
            <Button
              variant="ghost"
              className="-me-3 px-3 text-primary"
              aria-label={t("editLabel", { field: row.label })}
              onClick={row.onEdit}
            >
              {t("edit")}
            </Button>
          )}
        </div>
      ))}
    </dl>
  );
}
