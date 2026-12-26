import { ChevronDownIcon } from "lucide-react";
import type { Metadata } from "next";
import { useTranslations } from "next-intl";
import { getTranslations, setRequestLocale } from "next-intl/server";
import { use } from "react";
import { Button } from "@/components/ui/button";
import { ClaimAddress } from "@/features/landing/claim-address";
import { DayHero } from "@/features/landing/day-hero";
import { ShopDay } from "@/features/landing/shop-day";
import { ShopFront } from "@/features/landing/shop-front";
import { Street } from "@/features/street/street";
import { Link } from "@/i18n/navigation";
import type { Locale } from "@/i18n/routing";
import { DEMO_SLUG, shareable } from "@/lib/seo";

const QUESTIONS = ["account", "race", "cancel", "rules", "language"] as const;
const STEPS = ["services", "hours", "share"] as const;

export async function generateMetadata({
  params,
}: PageProps<"/[locale]">): Promise<Metadata> {
  const { locale } = await params;
  const t = await getTranslations({
    locale: locale as Locale,
    namespace: "metadata",
  });
  return shareable({
    locale: locale as Locale,
    path: "",
    // The brand is already in this one, so the layout's template must not add it again.
    title: { absolute: t("title") },
    description: t("description"),
    image: "coral",
  });
}

export default function HomePage({ params }: PageProps<"/[locale]">) {
  const { locale } = use(params);
  setRequestLocale(locale as Locale);
  const t = useTranslations("landing");
  const signs = {
    salons: t("signs.salons"),
    clinics: t("signs.clinics"),
    tutoring: t("signs.tutoring"),
    courts: t("signs.courts"),
  };

  return (
    <>
      <DayHero slug={DEMO_SLUG} signs={signs} />
      <ShopDay />
      <ShopFront />

      <section id="start" className="bg-tint">
        <div className="mx-auto grid w-full max-w-6xl gap-x-20 gap-y-12 px-4 py-20 sm:px-6 lg:grid-cols-[1.25fr_1fr] lg:py-28">
          <div className="min-w-0">
            <h2 className="mb-8 text-3xl leading-snug font-bold sm:text-[2.6rem] sm:leading-[1.35]">
              {t("start.title")}
            </h2>
            <ClaimAddress />
          </div>
          <ol className="flex flex-col gap-7 self-center">
            {STEPS.map((step, index) => (
              <li key={step} className="grid grid-cols-[3rem_1fr] gap-x-4">
                <span
                  aria-hidden
                  className="flex size-12 items-center justify-center rounded-full bg-sun font-heading text-xl font-bold text-sun-foreground"
                >
                  {index + 1}
                </span>
                <div>
                  <h3 className="text-lg font-semibold">
                    {t(`start.steps.${step}.title`)}
                  </h3>
                  <p className="text-muted-foreground">
                    {t(`start.steps.${step}.text`)}
                  </p>
                </div>
              </li>
            ))}
          </ol>
        </div>
      </section>

      <section id="faq" className="bg-background">
        <div className="mx-auto grid w-full max-w-6xl gap-x-16 gap-y-8 px-4 py-20 sm:px-6 lg:grid-cols-[1fr_1.6fr] lg:py-28">
          <h2 className="text-3xl leading-snug font-bold sm:text-[2.6rem] sm:leading-[1.35]">
            {t("faq.title")}
          </h2>
          <div className="divide-y">
            {QUESTIONS.map((question) => (
              <details key={question} name="faq" className="faq group">
                <summary className="flex min-h-18 cursor-pointer list-none items-center justify-between gap-4 rounded-lg py-4 text-lg font-semibold outline-none focus-visible:ring-3 focus-visible:ring-ring/50 [&::-webkit-details-marker]:hidden">
                  {t(`faq.items.${question}.q`)}
                  <ChevronDownIcon
                    aria-hidden
                    className="size-5 shrink-0 text-primary transition-transform duration-300 group-open:rotate-180"
                  />
                </summary>
                <p className="max-w-2xl pb-6 text-muted-foreground">
                  {t(`faq.items.${question}.a`)}
                </p>
              </details>
            ))}
          </div>
        </div>
      </section>

      {/* The day ends here: shutters down, lights on, and the page still taking bookings. */}
      <section
        data-tone="night"
        className="closing relative isolate overflow-clip pt-20 text-center text-white sm:pt-28"
      >
        <div aria-hidden className="hero-sky hero-night opacity-100!" />
        <div className="mx-auto flex max-w-3xl flex-col items-center px-4 sm:px-6">
          <h2 className="text-4xl leading-snug font-extrabold sm:text-6xl sm:leading-[1.3]">
            <span className="block">{t("closing.first")}</span>
            <span className="block text-[#ffd56a]">{t("closing.second")}</span>
          </h2>
          <p className="mt-5 max-w-lg text-lg text-[#d5dcf8]">
            {t("closing.text")}
          </p>
          <div className="mt-8 flex flex-wrap justify-center gap-3">
            <Button asChild size="lg" variant="sun">
              <Link href="/register">{t("hero.create")}</Link>
            </Button>
            <Button asChild size="lg" variant="glass">
              <Link href={`/b/${DEMO_SLUG}`}>{t("hero.tryDemo")}</Link>
            </Button>
          </div>
        </div>
        <Street
          signs={signs}
          className="mt-10 h-[13.5rem] w-full sm:h-[17rem] lg:h-[20rem]"
        />
        <footer className="bg-[#1a2553] text-start">
          <div className="mx-auto flex w-full max-w-6xl flex-col gap-4 px-4 pt-4 pb-8 text-sm text-[#c3cdf0] sm:px-6 md:flex-row md:items-center md:justify-between">
            <p className="max-w-xl">{t("footer")}</p>
            <nav aria-label={t("footerLabel")} className="flex gap-6">
              <Link
                href="/login"
                className="flex min-h-11 items-center font-medium text-white underline-offset-4 hover:underline"
              >
                {t("footerLogin")}
              </Link>
              <Link
                href={`/b/${DEMO_SLUG}`}
                className="flex min-h-11 items-center font-medium text-white underline-offset-4 hover:underline"
              >
                {t("footerDemo")}
              </Link>
            </nav>
          </div>
        </footer>
      </section>
    </>
  );
}
