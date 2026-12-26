"use client";

import { CheckIcon, PlusIcon } from "lucide-react";
import type { OwnerService } from "@/lib/api/owner";
import { cn } from "@/lib/utils";

/** The services a person offers, as buttons that stay pressed. */
export function ServicePicker({
  label,
  services,
  selected,
  onChange,
}: {
  label: string;
  services: readonly OwnerService[];
  selected: readonly string[];
  onChange: (ids: string[]) => void;
}) {
  return (
    <div role="group" aria-label={label} className="flex flex-wrap gap-2">
      {services.map(({ id, name }) => {
        const isSelected = selected.includes(id);
        const Icon = isSelected ? CheckIcon : PlusIcon;
        return (
          <button
            key={id}
            type="button"
            aria-pressed={isSelected}
            onClick={() =>
              onChange(
                isSelected
                  ? selected.filter((item) => item !== id)
                  : [...selected, id],
              )
            }
            className={cn(
              "flex min-h-11 max-w-full items-center gap-2 rounded-full border-2 px-4 text-start font-medium transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
              isSelected
                ? "border-primary bg-tint text-tint-foreground"
                : "border-border text-muted-foreground hover:border-input hover:text-foreground",
            )}
          >
            <Icon aria-hidden className="size-4 shrink-0" />
            <bdi className="min-w-0 truncate">{name}</bdi>
          </button>
        );
      })}
    </div>
  );
}
