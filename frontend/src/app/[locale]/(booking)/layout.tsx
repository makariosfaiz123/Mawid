import { BrandLink } from "@/components/brand-link";
import { LanguageSwitcher } from "@/components/language-switcher";
import { ThemeToggle } from "@/components/theme-toggle";

/** Customers come here for one shop, so the bar stays small and the shop's own sign comes first. */
export default function BookingLayout({ children }: LayoutProps<"/[locale]">) {
  return (
    <>
      <header className="bg-card">
        <div className="mx-auto flex h-16 w-full max-w-6xl items-center justify-between px-4 sm:px-6">
          <BrandLink />
          <div className="-me-3 flex items-center gap-1">
            <ThemeToggle />
            <LanguageSwitcher />
          </div>
        </div>
      </header>
      <main id="content" className="flex flex-1 flex-col">
        {children}
      </main>
    </>
  );
}
