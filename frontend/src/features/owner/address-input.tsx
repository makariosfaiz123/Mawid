"use client";

import { CheckIcon } from "lucide-react";
import type { ComponentProps } from "react";
import { Spinner } from "@/components/ui/spinner";
import { SITE_URL } from "@/lib/env";
import { cn } from "@/lib/utils";
import { toSlug } from "./slug";
import type { SlugStatus } from "./use-slug-status";

/** The page's address as customers will see it: the site's part is fixed and only the shop's part is typed. */
export function AddressInput({
  value,
  onChange,
  status,
  className,
  ...props
}: Omit<ComponentProps<"input">, "value" | "onChange"> & {
  value: string;
  onChange: (slug: string) => void;
  status: SlugStatus;
}) {
  return (
    <div
      dir="ltr"
      className={cn(
        "flex h-11 w-full min-w-0 items-center rounded-lg border border-input bg-card ps-4 pe-3 focus-within:border-ring focus-within:ring-3 focus-within:ring-ring/40",
        className,
      )}
    >
      <span className="hidden shrink-0 text-base text-muted-foreground min-[22rem]:inline">
        {new URL(SITE_URL).host}/b/
      </span>
      <input
        {...props}
        value={value}
        onChange={(event) => onChange(toSlug(event.target.value))}
        autoCapitalize="none"
        autoComplete="off"
        spellCheck={false}
        className="h-full w-full min-w-0 flex-1 bg-transparent font-heading font-semibold outline-none placeholder:font-normal placeholder:text-muted-foreground"
      />
      {status === "checking" && <Spinner aria-hidden />}
      {status === "free" && (
        <CheckIcon aria-hidden className="size-5 shrink-0 text-leaf" />
      )}
    </div>
  );
}
