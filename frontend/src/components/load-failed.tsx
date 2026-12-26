"use client";

import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { useErrorMessage } from "@/hooks/use-error-message";

export function LoadFailed({
  error,
  onRetry,
}: {
  error: unknown;
  onRetry: () => void;
}) {
  const t = useTranslations("common");
  const errorMessage = useErrorMessage();
  return (
    <div role="alert" className="flex flex-col items-start gap-3">
      <p>{errorMessage(error)}</p>
      <Button variant="outline" className="bg-card" onClick={onRetry}>
        {t("retry")}
      </Button>
    </div>
  );
}
