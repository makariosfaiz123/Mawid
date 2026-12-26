"use client";

import { MoonIcon, SunIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { isDark, useDark } from "@/hooks/use-dark";
import { THEME_KEY } from "@/lib/theme";

export function ThemeToggle() {
  const t = useTranslations("common");
  const dark = useDark();

  return (
    <Button
      variant="ghost"
      size="icon"
      aria-label={dark ? t("toLight") : t("toDark")}
      title={dark ? t("toLight") : t("toDark")}
      onClick={() => {
        const next = !isDark();
        document.documentElement.classList.toggle("dark", next);
        try {
          localStorage.setItem(THEME_KEY, next ? "dark" : "light");
        } catch {
          // Storage is blocked: the choice still applies to this page.
        }
      }}
    >
      {dark ? <SunIcon /> : <MoonIcon />}
    </Button>
  );
}
