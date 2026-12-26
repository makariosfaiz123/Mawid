"use client";

import { CheckIcon, CopyIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { SITE_URL } from "@/lib/env";
import { cn } from "@/lib/utils";

/** Without a language in it: short enough to print, and the site picks its default language. */
export const publicLink = (slug: string) => `${SITE_URL}/b/${slug}`;

export function CopyLink({
  slug,
  className,
}: {
  slug: string;
  className?: string;
}) {
  const t = useTranslations("owner.link");
  const [copied, setCopied] = useState(false);
  const link = publicLink(slug);

  useEffect(() => {
    if (!copied) return;
    const timer = setTimeout(() => setCopied(false), 2000);
    return () => clearTimeout(timer);
  }, [copied]);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link);
      setCopied(true);
    } catch {
      toast.error(t("copyFailed"));
    }
  };

  return (
    <div
      className={cn(
        "flex min-w-0 items-center gap-1 rounded-xl bg-muted ps-4 pe-1",
        className,
      )}
    >
      <bdi dir="ltr" className="min-w-0 flex-1 truncate text-start">
        {link.replace(/^https?:\/\//, "")}
      </bdi>
      <Button variant="ghost" className="my-0.5 shrink-0" onClick={copy}>
        {copied ? (
          <CheckIcon aria-hidden className="text-leaf" />
        ) : (
          <CopyIcon aria-hidden />
        )}
        <span aria-live="polite">{copied ? t("copied") : t("copy")}</span>
      </Button>
    </div>
  );
}
