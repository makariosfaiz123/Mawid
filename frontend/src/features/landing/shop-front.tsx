"use client";

import { useGSAP } from "@gsap/react";
import gsap from "gsap";
import {
  GraduationCapIcon,
  ScissorsIcon,
  StethoscopeIcon,
  VolleyballIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useRef, useState, type CSSProperties } from "react";
import { AwningEdge } from "@/components/awning-edge";
import { useDuration } from "@/hooks/use-duration";
import { formatPrice } from "@/lib/format";
import { cn } from "@/lib/utils";

gsap.registerPlugin(useGSAP);

const SHOPS = [
  {
    key: "salons",
    icon: ScissorsIcon,
    awning: "#fb7457",
    wall: "#ffd8c4",
    menu: [
      { item: "a", minutes: 30, price: 150 },
      { item: "b", minutes: 15, price: 80 },
      { item: "c", minutes: 90, price: 400 },
    ],
  },
  {
    key: "clinics",
    icon: StethoscopeIcon,
    awning: "#35a37e",
    wall: "#dff3ec",
    menu: [
      { item: "a", minutes: 30, price: 300 },
      { item: "b", minutes: 15, price: 150 },
      { item: "c", minutes: 60, price: 700 },
    ],
  },
  {
    key: "tutoring",
    icon: GraduationCapIcon,
    awning: "#f0a51d",
    wall: "#ffe9b4",
    menu: [
      { item: "a", minutes: 60, price: 200 },
      { item: "b", minutes: 90, price: 250 },
      { item: "c", minutes: 45, price: 100 },
    ],
  },
  {
    key: "courts",
    icon: VolleyballIcon,
    awning: "#2d57c9",
    wall: "#d5ebfb",
    menu: [
      { item: "a", minutes: 90, price: 500 },
      { item: "b", minutes: 60, price: 350 },
      { item: "c", minutes: 240, price: 1800 },
    ],
  },
] as const;

/** One shop that changes trade: the shutter comes down, the sign and the menu change, and it opens again. */
export function ShopFront() {
  const t = useTranslations("landing.shops");
  const locale = useLocale();
  const duration = useDuration();
  const root = useRef<HTMLDivElement>(null);
  const [selected, setSelected] = useState(0);
  const [shown, setShown] = useState(0);
  const shop = SHOPS[shown];

  const { contextSafe } = useGSAP({ scope: root });
  const choose = contextSafe((next: number) => {
    setSelected(next);
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      setShown(next);
      return;
    }
    gsap
      .timeline({ defaults: { overwrite: true } })
      .to("[data-shutter]", { scaleY: 1, duration: 0.32, ease: "power2.in" })
      .call(() => setShown(next))
      .to("[data-shutter]", {
        scaleY: 0,
        duration: 0.7,
        ease: "power3.inOut",
        delay: 0.12,
      });
  });

  return (
    <section id="shops" className="overflow-x-clip bg-background">
      <div
        ref={root}
        className="mx-auto grid w-full max-w-6xl items-center gap-x-16 gap-y-10 px-4 py-20 sm:px-6 lg:grid-cols-[1fr_1.2fr] lg:py-28"
      >
        <div>
          <h2 className="text-3xl leading-snug font-bold sm:text-[2.6rem] sm:leading-[1.35]">
            {t("title")}
          </h2>
          <p className="mt-4 max-w-md text-lg text-muted-foreground">
            {t("text")}
          </p>
          <div
            role="group"
            aria-label={t("choose")}
            className="mt-8 grid grid-cols-2 gap-2.5"
          >
            {SHOPS.map(({ key, icon: Icon, awning }, index) => (
              <button
                key={key}
                type="button"
                aria-pressed={selected === index}
                onClick={() => choose(index)}
                className={cn(
                  "flex min-h-16 items-center gap-3 rounded-2xl border-2 bg-card px-4 text-start font-semibold transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
                  selected === index
                    ? "border-primary"
                    : "border-transparent hover:border-border",
                )}
              >
                <span
                  className="flex size-10 shrink-0 items-center justify-center rounded-xl text-white"
                  style={{ background: awning }}
                >
                  <Icon aria-hidden className="size-5" />
                </span>
                {t(`${key}.name`)}
              </button>
            ))}
          </div>
        </div>

        <div
          className="shop-wall rounded-[2rem] px-4 pt-5 pb-0 sm:px-8 sm:pt-7"
          style={{ "--wall": shop.wall } as CSSProperties}
        >
          <p className="mx-auto w-fit max-w-full truncate rounded-xl bg-[#1b2d5e] px-7 py-2.5 font-heading text-xl font-bold text-white sm:text-2xl">
            {t(`${shop.key}.sign`)}
          </p>
          <AwningEdge
            color={shop.awning}
            className="relative z-10 -mx-2 mt-5 h-12 sm:-mx-4 sm:h-16"
          />
          <div className="relative -mt-3 overflow-hidden rounded-t-2xl bg-[#1b2d5e] px-3 pt-8 sm:px-5 sm:pt-10">
            <div className="rounded-t-xl bg-white px-4 pt-5 pb-6 text-[#1b2d5e] sm:px-6">
              <p className="text-sm text-[#50618c]">{t("menu")}</p>
              <ul className="mt-2 divide-y divide-[#dfe7f3]">
                {shop.menu.map(({ item, minutes, price }) => (
                  <li
                    key={item}
                    className="flex min-h-17 items-center justify-between gap-4 py-3"
                  >
                    <span>
                      <span className="block text-lg font-semibold">
                        {t(`${shop.key}.${item}`)}
                      </span>
                      <span className="text-sm text-[#50618c]">
                        {duration(minutes)}
                      </span>
                    </span>
                    <span className="shrink-0 font-heading text-lg font-bold">
                      {formatPrice(price, locale)}
                    </span>
                  </li>
                ))}
              </ul>
            </div>
            <div
              data-shutter
              aria-hidden
              className="shop-shutter absolute inset-0"
            />
          </div>
        </div>
      </div>
    </section>
  );
}
