"use client";

import { ChevronDownIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { formatNumber } from "@/lib/format";

/** Archived services or people: out of the way, and one click from coming back. */
export function ArchivedList({
  title,
  items,
  busyId,
  onRestore,
}: {
  title: string;
  items: readonly { id: string; name: string }[];
  busyId?: string;
  onRestore: (id: string) => void;
}) {
  const t = useTranslations("owner.archived");
  const locale = useLocale();
  if (items.length === 0) return null;
  return (
    <details className="group mt-10">
      <summary className="flex min-h-11 w-fit cursor-pointer list-none items-center gap-2 rounded-lg font-semibold text-muted-foreground outline-none hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50 [&::-webkit-details-marker]:hidden">
        <ChevronDownIcon
          aria-hidden
          className="size-5 transition-transform duration-200 group-open:rotate-180"
        />
        {title} ({formatNumber(items.length, locale)})
      </summary>
      <ul className="mt-3 flex flex-col gap-2">
        {items.map((item) => (
          <li
            key={item.id}
            className="flex min-h-14 items-center justify-between gap-4 rounded-xl bg-muted ps-5 pe-2"
          >
            <bdi className="min-w-0 truncate text-muted-foreground">
              {item.name}
            </bdi>
            <Button
              variant="ghost"
              disabled={busyId === item.id}
              onClick={() => onRestore(item.id)}
              aria-label={t("restoreName", { name: item.name })}
            >
              {t("restore")}
            </Button>
          </li>
        ))}
      </ul>
    </details>
  );
}
