"use client";

import { useSearchParams } from "next/navigation";
import { toDate } from "./schedule";

export const SHOWN = [
  "current",
  "Confirmed",
  "Completed",
  "NoShow",
  "cancelled",
] as const;
export type Shown = (typeof SHOWN)[number];

type Address = {
  view: "day" | "week";
  /** Null follows today, also when the page stays open past midnight. */
  date: string | null;
  staffId: string | null;
  shown: Shown;
  openId: string | null;
  isBooking: boolean;
};

/** What the page shows lives in its address, so going back, refreshing and links from the toasts all work. */
export function useScheduleAddress() {
  const params = useSearchParams();
  const shown = params.get("status") as Shown | null;
  const address: Address = {
    view: params.get("view") === "week" ? "week" : "day",
    date: toDate(params.get("date")),
    staffId: params.get("staff"),
    shown: shown && SHOWN.includes(shown) ? shown : "current",
    openId: params.get("open"),
    isBooking: params.has("book"),
  };

  function update(change: Partial<Address>, replace = false) {
    const next = { ...address, ...change };
    const query = new URLSearchParams();
    if (next.view === "week") query.set("view", "week");
    if (next.date) query.set("date", next.date);
    if (next.staffId) query.set("staff", next.staffId);
    if (next.shown !== "current") query.set("status", next.shown);
    if (next.openId) query.set("open", next.openId);
    if (next.isBooking) query.set("book", "1");
    const text = query.toString();
    window.history[replace ? "replaceState" : "pushState"](
      null,
      "",
      window.location.pathname + (text && `?${text}`),
    );
  }

  return [address, update] as const;
}
