"use client";

import { useGSAP } from "@gsap/react";
import gsap from "gsap";
import { useLocale, useTranslations } from "next-intl";
import {
  useRef,
  useState,
  type CSSProperties,
  type PointerEvent as ReactPointerEvent,
} from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Street, type StreetSigns } from "@/features/street/street";
import { useDark } from "@/hooks/use-dark";
import { Link } from "@/i18n/navigation";
import { formatDateParts, formatTime } from "@/lib/format";
import { cn } from "@/lib/utils";
import { hourOf, hourUnder, nearest, skyAt, sunAt } from "./day";
import "./landing.css";
import { useDemoDay } from "./use-demo-day";

gsap.registerPlugin(useGSAP);

const OPENING_TIME = 11;
const EVENING_TIME = 19;

const order = (index: number) => ({ "--order": index }) as CSSProperties;

/**
 * The first screen is the product: drag the sun across the day and it stops at the demo salon's real free times, ready
 * to book. The sky and the street follow the hour.
 */
export function DayHero({ slug, signs }: { slug: string; signs: StreetSigns }) {
  const t = useTranslations("landing.hero");
  const locale = useLocale();
  const rtl = locale === "ar";
  const dark = useDark();
  const day = useDemoDay(slug);
  const [picked, setPicked] = useState<number | null>(null);

  const scene = useRef<HTMLDivElement>(null);
  const sky = useRef<HTMLDivElement>(null);
  const sun = useRef<HTMLDivElement>(null);
  const glow = useRef<HTMLDivElement>(null);
  const position = useRef({ hour: 9.4 });
  const dragging = useRef(false);

  const hours = day.slots?.map((slot) => hourOf(slot.localTime)) ?? [];
  // The dark theme opens on an evening time, so the page never flashes a bright sky at someone who asked for dark.
  const index = nearest(hours, picked ?? (dark ? EVENING_TIME : OPENING_TIME));
  const slot = day.slots?.[index];
  const hour = hours[index] ?? (dark ? EVENING_TIME : 10);
  const tone = skyAt(hour);

  useGSAP(
    () => {
      const place = () => {
        if (!sky.current || !sun.current) return;
        const { x, y } = sunAt(position.current.hour, rtl);
        gsap.set([sun.current, glow.current], {
          x: (x / 100) * sky.current.clientWidth,
          y: (y / 100) * sky.current.clientHeight,
        });
      };
      place();
      const resize = new ResizeObserver(place);
      if (sky.current) resize.observe(sky.current);

      const calm = window.matchMedia(
        "(prefers-reduced-motion: reduce)",
      ).matches;
      gsap.to(position.current, {
        hour,
        duration: calm ? 0 : dragging.current ? 0.25 : 1.1,
        ease: dragging.current ? "power2.out" : "power3.inOut",
        overwrite: true,
        onUpdate: place,
      });
      return () => resize.disconnect();
    },
    { dependencies: [hour, rtl] },
  );

  useGSAP(
    () => {
      gsap.matchMedia().add("(prefers-reduced-motion: no-preference)", () => {
        gsap.utils.toArray<HTMLElement>(".sky-cloud").forEach((cloud, i) => {
          gsap.to(cloud, {
            x: i % 2 ? -46 : 58,
            duration: 15 + i * 5,
            ease: "sine.inOut",
            repeat: -1,
            yoyo: true,
          });
        });
      });
    },
    { scope: scene },
  );

  const pickUnder = (event: { clientX: number }) => {
    if (!sky.current || hours.length === 0) return;
    const box = sky.current.getBoundingClientRect();
    const percent = ((event.clientX - box.left) / box.width) * 100;
    setPicked(hours[nearest(hours, hourUnder(percent, rtl))]);
  };

  const pointer = {
    onPointerDown: (event: ReactPointerEvent<HTMLDivElement>) => {
      if (event.pointerType === "mouse" && event.button !== 0) return;
      dragging.current = true;
      event.currentTarget.setPointerCapture(event.pointerId);
    },
    onPointerMove: (event: ReactPointerEvent<HTMLDivElement>) => {
      if (dragging.current) pickUnder(event);
    },
    onPointerUp: () => {
      dragging.current = false;
    },
    onPointerCancel: () => {
      dragging.current = false;
    },
  };

  const time = slot && formatTime(slot.startUtc, day.zone, locale);

  return (
    <section
      ref={scene}
      data-sky={tone}
      data-tone={tone === "night" ? "night" : "day"}
      data-shutters={day.slots || day.isFailed || day.isEmpty ? "open" : "shut"}
      className="hero relative isolate -mt-20 flex flex-col overflow-clip pt-27 sm:pt-28"
    >
      <div aria-hidden className="hero-sky hero-morning" />
      <div aria-hidden className="hero-sky hero-noon" />
      <div aria-hidden className="hero-sky hero-dusk" />
      <div aria-hidden className="hero-sky hero-night" />

      <div className="relative z-10 mx-auto flex w-full max-w-5xl flex-col items-center px-4 text-center sm:px-6">
        {/* No entrance here: these words are what a visitor waits for. */}
        <h1 className="text-[2.1rem] leading-[1.35] font-extrabold sm:text-[3.4rem] sm:leading-[1.28] lg:text-[4.1rem]">
          <span className="block">{t("titleFirst")}</span>
          <span className="block">{t("titleSecond")}</span>
        </h1>
        <p className="mt-3 max-w-2xl text-lg leading-relaxed sm:text-xl">
          {t("lead")}
        </p>
        <div
          className="mt-5 flex settle flex-wrap justify-center gap-3"
          style={order(1)}
        >
          <Button asChild size="lg" variant="sun">
            <Link href="/register">{t("create")}</Link>
          </Button>
          <Button asChild size="lg" variant="glass">
            <Link href={`/b/${slug}`}>{t("tryDemo")}</Link>
          </Button>
        </div>
      </div>

      <div
        className="relative mt-3 h-[17.5rem] touch-pan-y select-none sm:h-[clamp(19rem,41svh,28rem)]"
        onClick={pickUnder}
        {...pointer}
      >
        <Cloud className="top-[6%] left-[8%] w-32 sm:w-44" />
        <Cloud className="top-[24%] left-[68%] w-24 sm:w-36" />
        <Cloud className="top-[-14%] left-[84%] hidden w-40 sm:block" />

        {/* The same path as the sun, but behind the buildings. */}
        <div
          aria-hidden
          className="pointer-events-none absolute inset-x-[4%] top-6 lg:inset-x-[12%]"
        >
          <div ref={glow} className="hero-sun">
            <span className="hero-glow" />
          </div>
        </div>

        <Street
          signs={signs}
          className="absolute inset-x-0 bottom-0 h-[72%] w-full"
        />

        <div
          ref={sky}
          className="pointer-events-none absolute inset-x-[4%] top-6 h-[32%] lg:inset-x-[12%]"
        >
          {day.slots?.map((item, i) => {
            const { x, y } = sunAt(hours[i], rtl);
            return (
              <span
                key={item.startUtc}
                aria-hidden
                className="hero-dot"
                style={{ left: `${x}%`, top: `${y}%` }}
              />
            );
          })}
          <input
            type="range"
            className="peer sr-only"
            aria-label={t("slider")}
            aria-valuetext={time}
            min={0}
            max={Math.max(0, hours.length - 1)}
            value={index}
            disabled={hours.length === 0}
            onChange={(event) => setPicked(hours[Number(event.target.value)])}
          />
          <div ref={sun} aria-hidden className="hero-sun">
            <span className="hero-disc">{time}</span>
          </div>
        </div>
      </div>

      <div className="hero-ground relative z-10 px-4 pb-10 sm:px-6 sm:pb-14">
        <div className="mx-auto -mt-3 w-full max-w-5xl rounded-3xl bg-card p-4 text-card-foreground shadow-card sm:p-5">
          {day.isFailed || day.isEmpty ? (
            <div className="flex flex-col items-start justify-between gap-4 sm:flex-row sm:items-center">
              <p>{t(day.isEmpty ? "empty" : "unavailable")}</p>
              <Button asChild variant="outline">
                <Link href={`/b/${slug}`}>{t("open")}</Link>
              </Button>
            </div>
          ) : !slot || !day.business || !day.service || !day.staff ? (
            <div
              className="grid min-h-[9.5rem] items-center gap-4 lg:min-h-[4.5rem] lg:grid-cols-[1.2fr_1fr_auto]"
              aria-busy
            >
              <span className="sr-only">{t("loading")}</span>
              <Skeleton className="h-16 w-full" />
              <Skeleton className="h-16 w-full" />
              <Skeleton className="h-12 w-full lg:w-48" />
            </div>
          ) : (
            <div className="grid items-center gap-x-6 gap-y-4 lg:grid-cols-[auto_1fr_auto]">
              <div
                role="group"
                aria-label={t("day")}
                className="grid grid-cols-4 gap-1.5"
              >
                {day.dates.map((date) => {
                  const parts = formatDateParts(date, locale);
                  return (
                    <button
                      key={date}
                      type="button"
                      aria-pressed={date === day.date}
                      onClick={() => day.setDate(date)}
                      className={cn(
                        "flex min-w-16 flex-col items-center rounded-2xl px-2 py-2 leading-tight transition-colors outline-none focus-visible:ring-3 focus-visible:ring-ring/60",
                        date === day.date
                          ? "bg-primary text-primary-foreground"
                          : "bg-muted hover:bg-tint",
                      )}
                    >
                      <span className="text-sm">{parts.weekday}</span>
                      <span className="font-heading text-xl font-bold">
                        {parts.day}
                      </span>
                    </button>
                  );
                })}
              </div>
              <div className="min-w-0">
                <p className="font-semibold">
                  {t.rich("with", {
                    service: () => <bdi>{day.service?.name}</bdi>,
                    staff: () => <bdi>{day.staff?.name}</bdi>,
                  })}
                </p>
                <p className="text-sm text-muted-foreground">
                  {t.rich("hint", {
                    business: () => <bdi>{day.business?.name}</bdi>,
                  })}
                </p>
              </div>
              <Button asChild size="lg" className="w-full lg:w-auto">
                <Link
                  href={`/b/${slug}?service=${day.service.id}&staff=${day.staff.id}&date=${day.date}&time=${slot.startUtc}`}
                >
                  {t("book", { time: time ?? "" })}
                </Link>
              </Button>
            </div>
          )}
        </div>
      </div>
    </section>
  );
}

function Cloud({ className }: { className: string }) {
  return (
    <svg
      viewBox="0 0 160 62"
      aria-hidden
      className={cn("sky-cloud pointer-events-none absolute", className)}
    >
      <path d="M30 62a22 22 0 0 1-3-44 34 34 0 0 1 62-6 25 25 0 0 1 36 14 18 18 0 0 1 7 36z" />
    </svg>
  );
}
