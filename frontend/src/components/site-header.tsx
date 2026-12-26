"use client";

import { MenuIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet";
import { Link, usePathname } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { BrandLink } from "./brand-link";
import { LanguageSwitcher } from "./language-switcher";
import { ThemeToggle } from "./theme-toggle";

const SECTIONS = ["day", "shops", "start", "faq"] as const;
type Section = (typeof SECTIONS)[number];

/** Follows the section in the middle of the screen, on the home page only. */
function useCurrentSection(enabled: boolean) {
  const [current, setCurrent] = useState<Section | null>(null);

  useEffect(() => {
    if (!enabled) return;
    const observer = new IntersectionObserver(
      (entries) => {
        for (const { target, isIntersecting } of entries) {
          const id = target.id as Section;
          setCurrent((now) => (isIntersecting ? id : now === id ? null : now));
        }
      },
      { rootMargin: "-45% 0px -50% 0px" },
    );
    SECTIONS.forEach((id) => {
      const section = document.getElementById(id);
      if (section) observer.observe(section);
    });
    return () => observer.disconnect();
  }, [enabled]);

  return enabled ? current : null;
}

/** The public navigation: a floating bar with a small sun that crosses it as the page is read. */
export function SiteHeader() {
  const t = useTranslations("nav");
  const [open, setOpen] = useState(false);
  const current = useCurrentSection(usePathname() === "/");

  return (
    <header className="sticky top-0 z-40 px-3 pt-3 sm:px-5">
      <div className="nav-bar mx-auto flex h-15 w-full max-w-6xl items-center gap-2 rounded-2xl bg-card/92 ps-4 pe-2 shadow-card backdrop-blur-md">
        <BrandLink />
        <nav aria-label={t("label")} className="mx-auto hidden lg:block">
          <ul className="flex items-center gap-1">
            {SECTIONS.map((id) => (
              <li key={id}>
                <Link
                  href={`/#${id}`}
                  aria-current={current === id ? "location" : undefined}
                  className={cn(
                    "flex h-11 items-center rounded-xl px-4 text-[0.95rem] font-medium transition-colors outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50",
                    current === id && "bg-tint text-tint-foreground",
                  )}
                >
                  {t(id)}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
        <div className="ms-auto flex items-center gap-1 lg:ms-0">
          <ThemeToggle />
          <div className="hidden sm:block">
            <LanguageSwitcher />
          </div>
          <Button asChild variant="ghost" className="hidden md:inline-flex">
            <Link href="/login">{t("login")}</Link>
          </Button>
          <Button
            asChild
            variant="sun"
            className="ms-1 hidden min-[26rem]:inline-flex"
          >
            <Link href="/register">{t("create")}</Link>
          </Button>
          <Sheet open={open} onOpenChange={setOpen}>
            <SheetTrigger asChild>
              <Button
                variant="ghost"
                size="icon"
                aria-label={t("menu")}
                className="lg:hidden"
              >
                <MenuIcon className="size-5" />
              </Button>
            </SheetTrigger>
            <SheetContent
              side="top"
              className="rounded-b-3xl px-5 pt-5 pb-7"
              closeLabel={t("close")}
            >
              <SheetTitle className="px-1 text-lg">{t("menu")}</SheetTitle>
              <SheetDescription className="sr-only">
                {t("label")}
              </SheetDescription>
              <ul className="flex flex-col">
                {SECTIONS.map((id) => (
                  <li key={id}>
                    <SheetClose asChild>
                      <Link
                        href={`/#${id}`}
                        className="flex min-h-13 items-center rounded-xl px-1 font-heading text-xl font-semibold outline-none hover:text-primary focus-visible:ring-3 focus-visible:ring-ring/50"
                      >
                        {t(id)}
                      </Link>
                    </SheetClose>
                  </li>
                ))}
              </ul>
              <div className="grid grid-cols-2 gap-2">
                <SheetClose asChild>
                  <Button asChild size="lg" variant="outline">
                    <Link href="/login">{t("login")}</Link>
                  </Button>
                </SheetClose>
                <SheetClose asChild>
                  <Button asChild size="lg" variant="sun">
                    <Link href="/register">{t("create")}</Link>
                  </Button>
                </SheetClose>
              </div>
              <div className="-ms-2 sm:hidden">
                <LanguageSwitcher />
              </div>
            </SheetContent>
          </Sheet>
        </div>
      </div>
    </header>
  );
}
