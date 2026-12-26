"use client";

import { useSyncExternalStore } from "react";

function subscribe(onChange: () => void) {
  window.addEventListener("hashchange", onChange);
  return () => window.removeEventListener("hashchange", onChange);
}

function readToken() {
  const encoded = /[#&]token=([^&]*)/.exec(window.location.hash)?.[1] ?? "";
  try {
    return decodeURIComponent(encoded);
  } catch {
    return "";
  }
}

/** The token from an emailed link, an empty string when there is none, and null until the browser has the page. */
export function useHashToken(): string | null {
  return useSyncExternalStore<string | null>(subscribe, readToken, () => null);
}
