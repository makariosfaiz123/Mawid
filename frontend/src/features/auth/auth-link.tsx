import type { ReactNode } from "react";
import { Link } from "@/i18n/navigation";

/** The way from one sign-in page to another, with a full-size touch area that doesn't move the text around it. */
export function AuthLink({
  href,
  children,
}: {
  href: "/login" | "/register";
  children: ReactNode;
}) {
  return (
    <Link
      href={href}
      className="-my-2.5 inline-flex min-h-11 items-center font-semibold text-primary underline-offset-4 hover:underline"
    >
      {children}
    </Link>
  );
}
