"use client";

import { useTranslations } from "next-intl";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";

/** Appears once something has changed: save it, or go back to what was saved. */
export function SaveBar({
  visible,
  pending,
  disabled = false,
  onSave,
  onReset,
}: {
  visible: boolean;
  pending: boolean;
  disabled?: boolean;
  onSave: () => void;
  onReset: () => void;
}) {
  const t = useTranslations("owner.save");
  if (!visible) return null;
  return (
    <div className="sticky bottom-20 z-20 mt-6 flex settle flex-wrap items-center justify-between gap-3 rounded-2xl bg-[#1b2d5e] py-3 ps-5 pe-3 text-white shadow-card lg:bottom-4 dark:bg-[#33437f]">
      <p className="font-medium">{t("unsaved")}</p>
      <div className="flex gap-2">
        <Button
          type="button"
          variant="ghost"
          disabled={pending}
          onClick={onReset}
          className="text-white hover:bg-white/15 hover:text-white dark:hover:bg-white/15"
        >
          {t("reset")}
        </Button>
        <SubmitButton
          type="button"
          variant="sun"
          pending={pending}
          pendingLabel={t("pending")}
          disabled={disabled}
          onClick={onSave}
        >
          {t("save")}
        </SubmitButton>
      </div>
    </div>
  );
}
