import { useTranslations } from "next-intl";
import { Skeleton } from "@/components/ui/skeleton";

export default function Loading() {
  const t = useTranslations("common");

  return (
    <div aria-busy>
      <div className="shop-sky px-3 pt-6 sm:px-6 sm:pt-10">
        <div className="mx-auto flex w-full max-w-5xl flex-col items-center gap-4 rounded-t-3xl bg-card px-4 pt-8 pb-20">
          <Skeleton className="h-14 w-64 rounded-2xl" />
          <Skeleton className="h-5 w-72 max-w-full" />
        </div>
      </div>
      <div className="mx-auto flex w-full max-w-5xl flex-col gap-4 px-4 py-10 sm:px-6">
        {/* Shown only when the wait is long enough to need a reason. */}
        <p className="settle text-sm text-muted-foreground [animation-delay:3s]!">
          {t("waking")}
        </p>
        {Array.from({ length: 4 }, (_, index) => (
          <Skeleton key={index} className="h-18 w-full rounded-xl" />
        ))}
      </div>
    </div>
  );
}
