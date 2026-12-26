"use client";

import { useEffect, useState } from "react";

const EVERY_MS = 30_000;

/** The current time, kept fresh while the page is open. */
export function useNow() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), EVERY_MS);
    return () => clearInterval(timer);
  }, []);
  return now;
}
