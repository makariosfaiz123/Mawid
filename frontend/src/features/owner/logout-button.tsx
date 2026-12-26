"use client";

import { LogOutIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useState } from "react";
import { Button } from "@/components/ui/button";
import { Spinner } from "@/components/ui/spinner";
import { signOut } from "@/lib/session/client";

export function LogoutButton() {
  const t = useTranslations("owner.shell");
  const [leaving, setLeaving] = useState(false);
  return (
    <Button
      variant="ghost"
      aria-label={t("logout")}
      title={t("logout")}
      disabled={leaving}
      onClick={() => {
        setLeaving(true);
        signOut().catch(() => setLeaving(false));
      }}
      className="max-sm:w-11 max-sm:px-0"
    >
      {leaving ? (
        <Spinner aria-hidden />
      ) : (
        <LogOutIcon aria-hidden className="rtl:-scale-x-100" />
      )}
      <span className="max-sm:sr-only">{t("logout")}</span>
    </Button>
  );
}
