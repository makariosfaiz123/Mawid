"use client";

import {
  CalendarCheckIcon,
  CheckIcon,
  UserXIcon,
  XIcon,
  type LucideIcon,
} from "lucide-react";
import { useTranslations } from "next-intl";
import type { AppointmentStatus } from "@/lib/api/appointments";
import { cn } from "@/lib/utils";

const CANCELLED = "bg-muted text-muted-foreground";

/** The colours of an appointment. The words or an icon always say the same thing next to them. */
export const STATUS_COLOURS: Record<AppointmentStatus, string> = {
  Confirmed:
    "bg-[#d5ebfb] text-[#16356e] dark:bg-[#25457f] dark:text-[#dcf0fd]",
  Completed:
    "bg-[#d6f1e6] text-[#0d4a37] dark:bg-[#1d5442] dark:text-[#d6f5e8]",
  NoShow: "bg-[#ffd9cc] text-[#74260f] dark:bg-[#6b3426] dark:text-[#ffe2d8]",
  CancelledByCustomer: CANCELLED,
  CancelledByOwner: CANCELLED,
};

export const STATUS_ICONS: Record<AppointmentStatus, LucideIcon> = {
  Confirmed: CalendarCheckIcon,
  Completed: CheckIcon,
  NoShow: UserXIcon,
  CancelledByCustomer: XIcon,
  CancelledByOwner: XIcon,
};

export function StatusBadge({
  status,
  className,
}: {
  status: AppointmentStatus;
  className?: string;
}) {
  const t = useTranslations("owner.schedule.status");
  const Icon = STATUS_ICONS[status];
  return (
    <span
      className={cn(
        "inline-flex w-fit shrink-0 items-center gap-1.5 rounded-full px-3 py-1 text-sm font-semibold",
        STATUS_COLOURS[status],
        className,
      )}
    >
      <Icon aria-hidden className="size-4" />
      {t(status)}
    </span>
  );
}
