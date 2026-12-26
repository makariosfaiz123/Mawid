"use client";

import { CheckIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { useDuration } from "@/hooks/use-duration";
import type { Service, Staff } from "@/lib/api/public";
import { formatPrice } from "@/lib/format";
import { cn } from "@/lib/utils";

function Option({
  selected,
  onSelect,
  children,
}: {
  selected: boolean;
  onSelect: () => void;
  children: ReactNode;
}) {
  return (
    <li>
      <button
        type="button"
        aria-pressed={selected}
        onClick={onSelect}
        className={cn(
          "flex min-h-20 w-full items-center gap-4 rounded-2xl border-2 border-transparent bg-card px-5 py-4 text-start shadow-card transition-[border-color,translate] duration-200 outline-none hover:-translate-y-0.5 hover:border-primary/40 focus-visible:ring-3 focus-visible:ring-ring/50",
          selected && "border-primary",
        )}
      >
        {children}
        <span
          aria-hidden
          className={cn(
            "flex size-5 shrink-0 items-center justify-center rounded-full border border-input",
            selected && "border-primary bg-primary text-primary-foreground",
          )}
        >
          {selected && <CheckIcon className="size-3.5" />}
        </span>
      </button>
    </li>
  );
}

export function ServiceOptions({
  services,
  selectedId,
  onSelect,
}: {
  services: readonly Service[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const locale = useLocale();
  const duration = useDuration();

  return (
    <ul className="flex flex-col gap-3">
      {services.map((service) => (
        <Option
          key={service.id}
          selected={service.id === selectedId}
          onSelect={() => onSelect(service.id)}
        >
          <span className="min-w-0 flex-1">
            <bdi className="block text-lg font-semibold break-words">
              {service.name}
            </bdi>
            <span className="block text-sm text-muted-foreground">
              {duration(service.durationMinutes)}
            </span>
            {service.description && (
              <bdi className="mt-1 block text-sm break-words text-muted-foreground">
                {service.description}
              </bdi>
            )}
          </span>
          <span className="shrink-0 font-heading text-lg font-bold">
            {formatPrice(service.price, locale)}
          </span>
        </Option>
      ))}
    </ul>
  );
}

export function StaffOptions({
  staff,
  selectedId,
  onSelect,
}: {
  staff: readonly Staff[];
  selectedId: string | null | undefined;
  onSelect: (id: string | null) => void;
}) {
  const t = useTranslations("booking.staff");

  return (
    <ul className="grid grid-cols-1 gap-3 sm:grid-cols-2">
      {staff.length > 1 && (
        <Option selected={selectedId === null} onSelect={() => onSelect(null)}>
          <span className="min-w-0 flex-1">
            <span className="block text-lg font-semibold">{t("any")}</span>
            <span className="block text-sm text-muted-foreground">
              {t("anyHint")}
            </span>
          </span>
        </Option>
      )}
      {staff.map((person) => (
        <Option
          key={person.id}
          selected={person.id === selectedId}
          onSelect={() => onSelect(person.id)}
        >
          <span
            aria-hidden
            className="flex size-11 shrink-0 items-center justify-center rounded-full bg-tint font-heading font-bold text-tint-foreground"
          >
            {[...person.name][0]}
          </span>
          <bdi className="min-w-0 flex-1 text-lg font-semibold break-words">
            {person.name}
          </bdi>
        </Option>
      ))}
    </ul>
  );
}
