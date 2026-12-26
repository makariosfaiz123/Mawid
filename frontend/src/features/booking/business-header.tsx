import { MapPinIcon, PhoneIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { AwningEdge } from "@/components/awning-edge";
import { shopColours } from "@/features/street/colours";
import type { Business } from "@/lib/api/public";
import { cn } from "@/lib/utils";

/** The shop front: its sign, whether it is open for booking, and its awning over the page below. */
export function BusinessHeader({ business }: { business: Business }) {
  const t = useTranslations("booking.header");
  const accepting = business.isAcceptingBookings;

  const { awning, wall } = shopColours(business.slug);

  return (
    <div className="shop-sky px-3 pt-6 sm:px-6 sm:pt-10">
      <div
        className="mx-auto w-full max-w-5xl rounded-t-3xl px-4 pt-6 text-[#1b2d5e] sm:px-8 sm:pt-8"
        style={{ background: wall }}
      >
        <div className="flex flex-col items-center gap-4 text-center">
          <h1 className="max-w-full rounded-2xl bg-[#1b2d5e] px-7 py-3 text-2xl font-bold wrap-anywhere text-white sm:px-10 sm:py-4 sm:text-4xl">
            <bdi>{business.name}</bdi>
          </h1>
          <p
            className={cn(
              "flex items-center gap-2 rounded-full bg-white/80 px-4 py-1.5 text-sm font-semibold",
              !accepting && "text-[#8a2414]",
            )}
          >
            <span
              aria-hidden
              className={cn(
                "size-2.5 rounded-full",
                accepting ? "bg-[#1f8a66]" : "bg-current",
              )}
            />
            {accepting ? t("accepting") : t("notAccepting")}
          </p>
          {business.description && (
            <p className="max-w-prose">
              <bdi>{business.description}</bdi>
            </p>
          )}
          <dl className="flex flex-col items-center gap-x-8 text-sm sm:flex-row sm:flex-wrap sm:justify-center">
            {business.address && (
              <div className="flex min-h-8 items-center gap-2">
                <dt>
                  <MapPinIcon aria-hidden className="size-4" />
                  <span className="sr-only">{t("address")}</span>
                </dt>
                <dd>
                  <bdi>{business.address}</bdi>
                </dd>
              </div>
            )}
            {business.phone && (
              <div className="flex min-h-8 items-center gap-2">
                <dt>
                  <PhoneIcon aria-hidden className="size-4" />
                  <span className="sr-only">{t("phone")}</span>
                </dt>
                <dd>
                  <a
                    dir="ltr"
                    href={`tel:${business.phone.replace(/[^\d+]/g, "")}`}
                    className="inline-flex min-h-11 items-center underline-offset-4 hover:underline"
                  >
                    {business.phone}
                  </a>
                </dd>
              </div>
            )}
          </dl>
        </div>
        <AwningEdge
          color={awning}
          className="relative z-10 -mx-7 mt-4 h-11 sm:-mx-12 sm:h-14"
        />
      </div>
    </div>
  );
}
