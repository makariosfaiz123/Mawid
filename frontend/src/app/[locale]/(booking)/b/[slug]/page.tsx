import type { Metadata } from "next";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { notFound } from "next/navigation";
import { MessagePage } from "@/components/message-page";
import { Button } from "@/components/ui/button";
import { BookingFlow } from "@/features/booking/booking-flow";
import { BusinessHeader } from "@/features/booking/business-header";
import { ANY_STAFF, type Selection } from "@/features/booking/steps";
import { shopColours } from "@/features/street/colours";
import type { Locale } from "@/i18n/routing";
import { getBusiness } from "@/lib/api/business.server";
import type { Business } from "@/lib/api/public";
import { shareable } from "@/lib/seo";

type Props = PageProps<"/[locale]/b/[slug]">;

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { locale, slug } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  const business = await getBusiness(slug).catch(() => null);
  if (!business) return {};
  const values = { business: business.name };
  return shareable({
    locale: locale as Locale,
    path: `/b/${business.slug}`,
    title: t("booking", values),
    description: business.description || t("bookingDescription", values),
    image: shopColours(business.slug).colour,
  });
}

/** Choices carried in the address, kept only while they still make sense for this business. */
function readSelection(
  business: Business,
  query: Awaited<Props["searchParams"]>,
): Selection {
  const service = business.services.find((item) => item.id === query.service);
  const staff = business.staff.find(
    (item) =>
      item.id === query.staff && item.serviceIds.includes(service?.id ?? ""),
  );
  const staffId =
    service && query.staff === ANY_STAFF ? null : (staff?.id ?? undefined);
  const isDate =
    staffId !== undefined &&
    typeof query.date === "string" &&
    /^\d{4}-\d{2}-\d{2}$/.test(query.date);
  const isTime =
    isDate &&
    typeof query.time === "string" &&
    !Number.isNaN(Date.parse(query.time));

  return {
    serviceId: service?.id ?? null,
    staffId,
    date: isDate ? (query.date as string) : null,
    startUtc: isTime ? (query.time as string) : null,
  };
}

export default async function BookingPage({ params, searchParams }: Props) {
  const { locale, slug } = await params;
  setRequestLocale(locale as Locale);
  const business = await getBusiness(slug);
  if (!business) {
    notFound();
  }
  const t = await getTranslations("booking");
  const values = { business: business.name };

  return (
    <>
      <BusinessHeader business={business} />
      {!business.isAcceptingBookings ? (
        <MessagePage title={t("closed.title")} text={t("closed.text", values)}>
          {business.phone && (
            <Button asChild>
              <a href={`tel:${business.phone.replace(/[^\d+]/g, "")}`}>
                {t.rich("closed.call", {
                  phone: () => <bdi dir="ltr">{business.phone}</bdi>,
                })}
              </a>
            </Button>
          )}
        </MessagePage>
      ) : business.services.length === 0 ? (
        <MessagePage
          title={t("noServices.title")}
          text={t("noServices.text", values)}
        />
      ) : (
        <div className="mx-auto w-full max-w-5xl px-4 py-8 pb-24 sm:px-6 sm:py-10">
          <BookingFlow
            business={business}
            initialSelection={readSelection(business, await searchParams)}
          />
        </div>
      )}
    </>
  );
}
