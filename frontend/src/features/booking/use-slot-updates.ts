"use client";

import { useEffect, useEffectEvent } from "react";
import { API_BASE_URL } from "@/lib/env";

/**
 * Calls back when bookings at this business change, and after every reconnect because changes may have been missed.
 * Live updates are a bonus: when the connection fails, the page still works and refreshes on focus.
 */
export function useSlotUpdates(slug: string, onChange: () => void) {
  const handleChange = useEffectEvent(onChange);

  useEffect(() => {
    let stopped = false;
    let stop: (() => Promise<void>) | undefined;

    async function connect() {
      const { HubConnectionBuilder, LogLevel } =
        await import("@microsoft/signalr");
      if (stopped) return;

      const connection = new HubConnectionBuilder()
        .withUrl(
          `${API_BASE_URL}/hubs/public?slug=${encodeURIComponent(slug)}`,
          {
            withCredentials: false,
          },
        )
        .withAutomaticReconnect([0, 2000, 10_000, 30_000, 60_000])
        .configureLogging(LogLevel.None)
        .build();
      stop = () => connection.stop();
      connection.on("SlotsChanged", () => handleChange());
      connection.onreconnected(() => handleChange());
      await connection.start();
      if (stopped) await connection.stop();
    }

    connect().catch(() => undefined);
    return () => {
      stopped = true;
      stop?.().catch(() => undefined);
    };
  }, [slug]);
}
