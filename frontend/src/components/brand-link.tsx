import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { BrandMark } from "./brand-mark";

export function BrandLink({ className }: { className?: string }) {
  const t = useTranslations("common");
  return (
    <Link
      href="/"
      aria-label={`${t("brand")}: ${t("home")}`}
      className={cn(
        "flex h-11 items-center gap-2.5 rounded-xl font-heading text-xl font-bold outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
        className,
      )}
    >
      <BrandMark className="size-9" />
      {t("brand")}
    </Link>
  );
}
