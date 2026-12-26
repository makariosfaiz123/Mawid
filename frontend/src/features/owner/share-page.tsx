"use client";

import {
  DownloadIcon,
  ExternalLinkIcon,
  MessageCircleIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { shopColours } from "@/features/street/colours";
import { directionOf } from "@/i18n/routing";
import { CopyLink, publicLink } from "./copy-link";
import { useOwner } from "./owner-context";
import { PageHeading } from "./page-heading";
import { POSTER, drawPoster } from "./poster";

export function SharePage() {
  const t = useTranslations("owner.share");
  const locale = useLocale();
  const { business } = useOwner();
  const { name, slug } = business;
  const canvas = useRef<HTMLCanvasElement>(null);
  const link = publicLink(slug);
  const call = t("call");

  useEffect(() => {
    let isCurrent = true;
    const font = getComputedStyle(document.documentElement).getPropertyValue(
      "--font-alexandria",
    );
    const draw = () => {
      if (!isCurrent || !canvas.current) return;
      drawPoster(canvas.current, {
        name,
        call,
        link,
        font,
        direction: directionOf(locale),
        ...shopColours(slug),
      });
    };
    // Once with whatever is there, and again when the letters of the shop's name have arrived.
    draw();
    Promise.all([
      document.fonts.load(`700 80px ${font}`, name + call),
      document.fonts.load(`500 40px ${font}`, link),
    ])
      .then(draw)
      .catch(() => undefined);
    return () => {
      isCurrent = false;
    };
  }, [name, slug, link, call, locale]);

  const download = () =>
    canvas.current?.toBlob((blob) => {
      if (!blob) {
        toast.error(t("downloadFailed"));
        return;
      }
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = `${slug}-qr.png`;
      anchor.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    }, "image/png");

  return (
    <>
      <PageHeading title={t("title")} text={t("text")} />
      <div className="grid grid-cols-1 items-start gap-8 md:grid-cols-[minmax(0,1fr)_minmax(0,22rem)]">
        <div className="flex min-w-0 flex-col gap-6">
          <section className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
            <h2 className="mb-4 text-xl font-bold">{t("linkTitle")}</h2>
            <CopyLink slug={slug} />
            <div className="mt-4 flex flex-wrap gap-3">
              <Button asChild size="lg" variant="sun">
                <a
                  href={`https://wa.me/?text=${encodeURIComponent(t("message", { name, link }))}`}
                  target="_blank"
                  rel="noreferrer"
                >
                  <MessageCircleIcon aria-hidden />
                  {t("whatsapp")}
                </a>
              </Button>
              <Button asChild size="lg" variant="outline" className="bg-card">
                <a href={`/b/${slug}`} target="_blank">
                  <ExternalLinkIcon aria-hidden className="rtl:-scale-x-100" />
                  {t("viewPage")}
                </a>
              </Button>
            </div>
          </section>
          <section className="rounded-3xl bg-card p-5 shadow-card sm:p-7">
            <h2 className="text-xl font-bold">{t("posterTitle")}</h2>
            <p className="mt-1 mb-5 max-w-prose text-muted-foreground">
              {t("posterText")}
            </p>
            <Button size="lg" onClick={download}>
              <DownloadIcon aria-hidden />
              {t("download")}
            </Button>
          </section>
        </div>
        <canvas
          ref={canvas}
          width={POSTER.width}
          height={POSTER.height}
          role="img"
          aria-label={t("posterLabel", { name })}
          className="mx-auto h-auto w-full max-w-sm rounded-3xl shadow-card"
        />
      </div>
    </>
  );
}
