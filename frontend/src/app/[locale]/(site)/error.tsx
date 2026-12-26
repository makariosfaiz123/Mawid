"use client";

import { useTranslations } from "next-intl";
import { useTransition } from "react";
import { MessagePage } from "@/components/message-page";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";

export default function ErrorPage({ retry }: { retry: () => void }) {
  const t = useTranslations();
  const [retrying, startTransition] = useTransition();

  return (
    <MessagePage title={t("errorPage.title")} text={t("errorPage.text")}>
      <Button onClick={() => startTransition(retry)} disabled={retrying}>
        {retrying && <Spinner aria-hidden data-icon="inline-start" />}
        {t("common.retry")}
      </Button>
    </MessagePage>
  );
}
