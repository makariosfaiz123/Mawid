import type { ReactNode } from "react";
import { AwningEdge } from "@/components/awning-edge";
import { shopColours } from "@/features/street/colours";

/** An empty list says what belongs in it and offers the first step. */
export function EmptyState({
  slug,
  title,
  text,
  children,
}: {
  slug: string;
  title: string;
  text: string;
  children: ReactNode;
}) {
  return (
    <div className="mx-auto max-w-xl overflow-hidden rounded-3xl bg-card text-center shadow-card">
      <AwningEdge color={shopColours(slug).awning} className="h-10" />
      <div className="flex flex-col items-center gap-2 px-6 pt-8 pb-9">
        <h2 className="text-2xl font-bold">{title}</h2>
        <p className="mb-4 max-w-sm text-muted-foreground">{text}</p>
        {children}
      </div>
    </div>
  );
}
