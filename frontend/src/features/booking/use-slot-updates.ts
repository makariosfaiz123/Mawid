"use client";

import { useHub } from "@/hooks/use-hub";

/** Calls back when bookings at this business change, and after a reconnect because changes may have been missed. */
export const useSlotUpdates = (slug: string, onChange: () => void) =>
  useHub(
    `/hubs/public?slug=${encodeURIComponent(slug)}`,
    ["SlotsChanged"],
    () => onChange(),
  );
