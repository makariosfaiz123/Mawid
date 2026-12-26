"use client";

import { useEffect, useEffectEvent } from "react";
import { API_BASE_URL } from "@/lib/env";

/** Waits between attempts to reach a server that is asleep. The last one repeats. */
const DELAYS = [3000, 10_000, 30_000, 60_000];

/**
 * Listens to one of the API's hubs and calls back with each event, and with `"reconnected"` whenever events may have
 * been missed. Live updates are a bonus: when the connection fails, the page still works and refreshes on focus.
 */
export function useHub(
  path: string,
  events: readonly string[],
  onEvent: (event: string, payload: unknown) => void,
  getToken?: () => Promise<string>,
) {
  const handle = useEffectEvent(onEvent);
  const token = useEffectEvent(() => getToken?.() ?? "");
  const names = events.join();
  const needsToken = getToken !== undefined;

  useEffect(() => {
    let stopped = false;
    let stop: (() => Promise<void>) | undefined;
    let timer: ReturnType<typeof setTimeout> | undefined;

    async function open() {
      const { HubConnectionBuilder, LogLevel } =
        await import("@microsoft/signalr");
      if (stopped) return;

      const connection = new HubConnectionBuilder()
        .withUrl(`${API_BASE_URL}${path}`, {
          withCredentials: false,
          ...(needsToken && { accessTokenFactory: () => token() }),
        })
        .withAutomaticReconnect([0, 2000, 10_000, 30_000])
        .configureLogging(LogLevel.None)
        .build();
      stop = () => connection.stop();
      for (const name of names.split(",")) {
        connection.on(name, (payload: unknown) => handle(name, payload));
      }
      connection.onreconnected(() => handle("reconnected", null));
      connection.onclose(() => start(1));

      async function start(attempt: number) {
        if (stopped) return;
        try {
          await connection.start();
          if (stopped) await connection.stop();
          else if (attempt > 0) handle("reconnected", null);
        } catch {
          const delay = DELAYS[Math.min(attempt, DELAYS.length - 1)];
          timer = setTimeout(() => start(attempt + 1), delay);
        }
      }
      await start(0);
    }

    open().catch(() => undefined);
    return () => {
      stopped = true;
      clearTimeout(timer);
      stop?.().catch(() => undefined);
    };
  }, [path, names, needsToken]);
}
