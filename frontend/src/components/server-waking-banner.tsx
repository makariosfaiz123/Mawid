"use client";

import { useTranslations } from "next-intl";
import { useSyncExternalStore } from "react";
import { Spinner } from "@/components/ui/spinner";
import { isServerSlow, subscribeToPending } from "@/lib/api/pending";

export function ServerWakingBanner() {
  const t = useTranslations("common");
  const slow = useSyncExternalStore(
    subscribeToPending,
    isServerSlow,
    () => false,
  );

  return (
    <div
      role="status"
      className="pointer-events-none fixed inset-x-0 bottom-0 z-60 flex justify-center p-4"
    >
      {slow && (
        <p className="flex max-w-md animate-in items-center gap-3 rounded-lg bg-foreground px-4 py-3 text-sm text-background shadow-lg fade-in slide-in-from-bottom-4">
          <Spinner aria-hidden className="shrink-0" />
          {t("waking")}
        </p>
      )}
    </div>
  );
}
