import type { ReactNode } from "react";

export function PageHeading({
  title,
  text,
  children,
}: {
  title: ReactNode;
  text?: string;
  children?: ReactNode;
}) {
  return (
    <div className="mb-8 flex flex-wrap items-end justify-between gap-x-6 gap-y-4">
      <div className="min-w-0">
        <h1 className="text-3xl leading-snug font-bold wrap-anywhere sm:text-4xl sm:leading-snug">
          {title}
        </h1>
        {text && (
          <p className="mt-1 max-w-prose text-muted-foreground">{text}</p>
        )}
      </div>
      {children}
    </div>
  );
}
