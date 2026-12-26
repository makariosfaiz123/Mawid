"use client";

import {
  QueryClient,
  QueryClientProvider,
  isServer,
} from "@tanstack/react-query";
import { useEffect, type ReactNode } from "react";
import { DirectionProvider } from "@/components/ui/direction";
import { ApiError } from "@/lib/api/errors";
import { apiClient } from "@/lib/api/client";
import { ServerWakingBanner } from "./server-waking-banner";

function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: (failures, error) =>
          failures < 3 && !(error instanceof ApiError && !error.isTransient),
        retryDelay: (attempt) => Math.min(1000 * 2 ** attempt, 8000),
      },
    },
  });
}

let browserClient: QueryClient | undefined;

/** One client per server request, and a single one for the whole browser session. */
function getQueryClient() {
  if (isServer) {
    return createQueryClient();
  }
  return (browserClient ??= createQueryClient());
}

export function Providers({
  direction,
  children,
}: {
  direction: "rtl" | "ltr";
  children: ReactNode;
}) {
  // The API sleeps when idle; this starts it while the visitor is still reading. It does not touch the database.
  useEffect(() => {
    apiClient.GET("/health").catch(() => undefined);
  }, []);

  return (
    <QueryClientProvider client={getQueryClient()}>
      <DirectionProvider dir={direction}>
        {children}
        <ServerWakingBanner />
      </DirectionProvider>
    </QueryClientProvider>
  );
}
