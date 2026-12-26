"use client";

import { useTranslations } from "next-intl";
import type { FormEventHandler, ReactNode } from "react";
import { FormAlert } from "@/components/form-alert";
import { SubmitButton } from "@/components/submit-button";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldGroup } from "@/components/ui/field";

/** The frame around every small form of the dashboard. */
export function EditorDialog({
  title,
  text,
  onClose,
  onSubmit,
  pending,
  error,
  children,
}: {
  title: string;
  text?: string;
  onClose: () => void;
  onSubmit: FormEventHandler;
  pending: boolean;
  error?: string;
  children: ReactNode;
}) {
  const t = useTranslations("owner.save");
  const tCommon = useTranslations("common");
  return (
    <Dialog open onOpenChange={(open) => !open && !pending && onClose()}>
      <DialogContent
        showCloseButton={false}
        className="max-h-[calc(100dvh-1.5rem)] overflow-y-auto sm:max-w-lg"
      >
        <DialogHeader>
          <DialogTitle className="text-xl font-bold">{title}</DialogTitle>
          <DialogDescription className={text ? "text-base" : "sr-only"}>
            {text ?? title}
          </DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={onSubmit} className="flex flex-col gap-6">
          <FieldGroup>
            {error && <FormAlert>{error}</FormAlert>}
            {children}
          </FieldGroup>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              disabled={pending}
              onClick={onClose}
            >
              {tCommon("cancel")}
            </Button>
            <SubmitButton
              variant="sun"
              pending={pending}
              pendingLabel={t("pending")}
            >
              {t("save")}
            </SubmitButton>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
