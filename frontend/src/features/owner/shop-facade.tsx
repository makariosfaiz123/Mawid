import type { ReactNode } from "react";
import { AwningEdge } from "@/components/awning-edge";
import { shopColours } from "@/features/street/colours";
import { cn } from "@/lib/utils";

/**
 * The owner's own shop: its sign, its awning and a shutter that rises as the shop gets ready to take bookings.
 * `opened` goes from 0 (shut) to 1 (open).
 */
export function ShopFacade({
  name,
  slug,
  opened,
  status,
  children,
  className,
}: {
  name: string;
  slug: string;
  opened: number;
  status: string;
  children?: ReactNode;
  className?: string;
}) {
  const { awning, wall } = shopColours(slug);
  const isOpen = opened >= 1;

  return (
    <div
      className={cn(
        "overflow-hidden rounded-3xl px-4 pt-5 text-[#1b2d5e] transition-colors duration-500 sm:px-7 sm:pt-7",
        className,
      )}
      style={{ background: wall }}
    >
      <p className="mx-auto w-fit max-w-full rounded-2xl bg-[#1b2d5e] px-6 py-2.5 text-center font-heading text-xl font-bold wrap-anywhere text-white sm:text-2xl">
        <bdi>{name}</bdi>
      </p>
      <p className="mx-auto mt-3 flex w-fit items-center gap-2 rounded-full bg-white/80 px-4 py-1 text-sm font-semibold">
        <span
          aria-hidden
          className={cn(
            "size-2.5 rounded-full",
            isOpen ? "bg-[#1f8a66]" : "bg-[#c2452c]",
          )}
        />
        {status}
      </p>
      <AwningEdge
        color={awning}
        className="relative z-10 -mx-2 mt-4 h-11 sm:-mx-4 sm:h-14"
      />
      <div className="relative -mt-3 overflow-hidden rounded-t-2xl bg-[#1b2d5e] px-3 pt-7 sm:px-5 sm:pt-9">
        <div className="min-h-44 rounded-t-xl bg-white px-4 pt-4 pb-5 sm:px-5">
          {children}
        </div>
        <div
          aria-hidden
          className="facade-shutter absolute inset-0"
          style={{ transform: `scaleY(${1 - Math.min(1, opened) * 0.999})` }}
        />
      </div>
    </div>
  );
}
