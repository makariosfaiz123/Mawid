import type { ReactNode } from "react";

export function AuthCard({
  title,
  text,
  children,
  footer,
}: {
  title: string;
  text?: string;
  children: ReactNode;
  footer?: ReactNode;
}) {
  return (
    <div className="w-full max-w-md settle rounded-3xl bg-card p-6 text-card-foreground shadow-card sm:p-8">
      <h1 className="text-2xl font-bold sm:text-3xl">{title}</h1>
      {text && <p className="mt-2 text-muted-foreground">{text}</p>}
      <div className="mt-6">{children}</div>
      {footer && (
        <div className="mt-6 border-t pt-4 text-muted-foreground">{footer}</div>
      )}
    </div>
  );
}
