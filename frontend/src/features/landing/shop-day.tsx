"use client";

import { useGSAP } from "@gsap/react";
import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import {
  BellRingIcon,
  CalendarCheckIcon,
  MoonStarIcon,
  RotateCcwIcon,
  ShieldCheckIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useRef, useState } from "react";
import { formatTime } from "@/lib/format";
import { cn } from "@/lib/utils";

gsap.registerPlugin(useGSAP, ScrollTrigger);

const OPEN = 10;
const HOURS = 10;
const STAFF = ["first", "second", "third"] as const;

const CHAPTERS = [
  { key: "open", icon: CalendarCheckIcon, hour: 10 },
  { key: "race", icon: ShieldCheckIcon, hour: 12 },
  { key: "cancel", icon: RotateCcwIcon, hour: 15 },
  { key: "remind", icon: BellRingIcon, hour: 17.5 },
  { key: "close", icon: MoonStarIcon, hour: 20 },
] as const;

type Service = "checkup" | "followup" | "cleaning" | "braces";
type Entry = {
  staff: number;
  start: number;
  length: number;
  service: Service;
  customer: 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11;
  /** The chapters during which this appointment is on the board. */
  from?: number;
  until?: number;
};

const ENTRIES: readonly Entry[] = [
  { staff: 0, start: 10, length: 0.75, service: "cleaning", customer: 0 },
  { staff: 1, start: 10.5, length: 0.75, service: "checkup", customer: 1 },
  { staff: 2, start: 11, length: 1.5, service: "braces", customer: 2 },
  { staff: 1, start: 13, length: 0.75, service: "followup", customer: 3 },
  { staff: 0, start: 15, length: 0.75, service: "checkup", customer: 4 },
  { staff: 2, start: 17, length: 0.75, service: "cleaning", customer: 5 },
  {
    staff: 0,
    start: 12,
    length: 0.75,
    service: "checkup",
    customer: 6,
    from: 1,
  },
  {
    staff: 1,
    start: 16,
    length: 0.75,
    service: "cleaning",
    customer: 7,
    until: 1,
  },
  {
    staff: 1,
    start: 16,
    length: 0.75,
    service: "checkup",
    customer: 8,
    from: 2,
  },
  {
    staff: 2,
    start: 13.5,
    length: 0.75,
    service: "checkup",
    customer: 9,
    from: 3,
  },
  {
    staff: 0,
    start: 18,
    length: 1.5,
    service: "braces",
    customer: 10,
    from: 3,
  },
  {
    staff: 1,
    start: 18.5,
    length: 0.75,
    service: "followup",
    customer: 11,
    from: 4,
  },
];

const TINTS: Record<Service, string> = {
  checkup: "bg-[#d5ebfb] text-[#16356e]",
  followup: "bg-[#ffe6ae] text-[#5b3a00]",
  cleaning: "bg-[#d6f1e6] text-[#0d4a37]",
  braces: "bg-[#ffd9cc] text-[#74260f]",
};

const percent = (hour: number) => `${((hour - OPEN) / HOURS) * 100}%`;

/** A sample working day that fills itself in while the page scrolls, one chapter at a time. */
export function ShopDay() {
  const t = useTranslations("landing.day");
  const locale = useLocale();
  const root = useRef<HTMLDivElement>(null);
  const [chapter, setChapter] = useState(0);

  useGSAP(
    () => {
      gsap.utils
        .toArray<HTMLElement>("[data-chapter]")
        .forEach((element, index) => {
          ScrollTrigger.create({
            trigger: element,
            start: "top 62%",
            end: "bottom 62%",
            onToggle: ({ isActive }) => isActive && setChapter(index),
          });
        });
      // The "now" line belongs to the reader: it moves exactly as far as they scroll.
      gsap.fromTo(
        "[data-now]",
        { yPercent: 0 },
        {
          yPercent: 99,
          ease: "none",
          scrollTrigger: {
            trigger: "[data-chapters]",
            start: "top 62%",
            end: "bottom 62%",
            scrub: 0.4,
          },
        },
      );
    },
    { scope: root },
  );

  const clock = (hour: number) => {
    const minutes = Math.round((hour % 1) * 60);
    const text = `${String(Math.floor(hour)).padStart(2, "0")}:${String(minutes).padStart(2, "0")}`;
    return formatTime(`2026-12-27T${text}:00Z`, "UTC", locale);
  };
  const Icon = CHAPTERS[chapter].icon;

  return (
    <section id="day" ref={root} className="day-ground">
      <div className="mx-auto grid w-full max-w-6xl gap-x-16 px-4 pt-20 pb-16 sm:px-6 lg:grid-cols-[1fr_1.15fr] lg:pt-28 lg:pb-24">
        <h2 className="text-3xl leading-snug font-bold sm:text-[2.6rem] sm:leading-[1.35] lg:col-span-2 lg:max-w-3xl">
          {t("title")}
        </h2>

        <div className="sticky top-20 z-10 order-first mt-0 self-start max-lg:order-none max-lg:mt-8 lg:top-24 lg:order-2 lg:mt-14">
          <figure
            data-tone={chapter === 4 ? "night" : "day"}
            className="overflow-hidden rounded-3xl bg-card shadow-card"
          >
            <figcaption className="flex items-center justify-between gap-3 border-b px-4 py-3 text-sm sm:px-5">
              <span className="font-semibold">{t("board")}</span>
              <span className="text-muted-foreground">{t("sample")}</span>
            </figcaption>
            <div className="grid grid-cols-[3rem_repeat(3,1fr)] border-b text-center text-sm font-medium sm:grid-cols-[4rem_repeat(3,1fr)]">
              <span />
              {STAFF.map((person) => (
                <span key={person} className="border-s py-2">
                  {t(`staff.${person}`)}
                </span>
              ))}
            </div>
            <div className="relative h-[min(17rem,38dvh)] lg:h-[min(31rem,62dvh)]">
              {Array.from({ length: HOURS }, (_, index) => (
                <div
                  key={index}
                  className="absolute inset-x-0 border-t border-border/70 first:border-t-0"
                  style={{ top: percent(OPEN + index) }}
                >
                  <span
                    className={cn(
                      "block ps-2 pt-0.5 text-[0.7rem] text-muted-foreground tabular-nums sm:ps-3 sm:text-xs",
                      index % 2 === 1 && "max-lg:hidden",
                    )}
                  >
                    {clock(OPEN + index).replace(":00", "")}
                  </span>
                </div>
              ))}
              <div className="absolute inset-y-0 start-12 end-0 sm:start-16">
                {ENTRIES.map((entry) => {
                  const shown =
                    chapter >= (entry.from ?? 0) &&
                    chapter <= (entry.until ?? CHAPTERS.length);
                  return (
                    <div
                      key={`${entry.staff}-${entry.customer}`}
                      data-shown={shown}
                      aria-hidden={!shown}
                      className="day-entry absolute w-1/3 px-0.5 py-px sm:px-1"
                      style={{
                        insetInlineStart: `${(entry.staff / 3) * 100}%`,
                        top: percent(entry.start),
                        height: `${(entry.length / HOURS) * 100}%`,
                      }}
                    >
                      <div
                        className={cn(
                          "flex h-full items-center gap-x-2 overflow-hidden rounded-lg px-2 text-[0.72rem] leading-tight sm:text-sm",
                          TINTS[entry.service],
                        )}
                      >
                        <span className="truncate font-semibold">
                          {t(`customers.c${entry.customer}`)}
                        </span>
                        <span className="hidden truncate xl:inline">
                          {t(`services.${entry.service}`)}
                        </span>
                      </div>
                    </div>
                  );
                })}
              </div>
              <div
                data-now
                aria-hidden
                className="pointer-events-none absolute inset-0"
              >
                <div className="flex items-center">
                  <span className="-ms-1 size-3 rounded-full bg-coral" />
                  <span className="h-0.5 flex-1 bg-coral" />
                </div>
              </div>
            </div>
            <div className="flex min-h-16 items-center gap-3 bg-foreground px-4 py-3 text-sm text-background sm:px-5 sm:text-base">
              <Icon aria-hidden className="size-5 shrink-0 text-sun" />
              <p key={chapter} className="day-event">
                {t(`chapters.${CHAPTERS[chapter].key}.event`)}
              </p>
            </div>
          </figure>
        </div>

        <ol data-chapters className="lg:mt-6">
          {CHAPTERS.map(({ key, hour }, index) => (
            <li
              key={key}
              data-chapter
              data-active={chapter === index}
              className="day-chapter flex min-h-[46dvh] flex-col justify-center py-8 first:min-h-[30dvh] lg:min-h-[62dvh] lg:first:min-h-[62dvh]"
            >
              <span className="font-heading text-lg font-bold text-primary tabular-nums">
                {clock(hour)}
              </span>
              <h3 className="mt-1 font-heading text-2xl leading-snug font-bold sm:text-3xl">
                {t(`chapters.${key}.title`)}
              </h3>
              <p className="mt-3 max-w-md text-lg text-muted-foreground">
                {t(`chapters.${key}.text`)}
              </p>
            </li>
          ))}
        </ol>
      </div>
    </section>
  );
}
