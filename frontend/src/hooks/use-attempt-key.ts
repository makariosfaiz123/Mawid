"use client";

import { useRef } from "react";

/** Works on plain http too, unlike `crypto.randomUUID`. */
const newKey = () =>
  Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) =>
    byte.toString(16).padStart(2, "0"),
  ).join("");

/**
 * The `Idempotency-Key` of a booking. Sending the same booking again keeps its key, so a booking whose answer got lost
 * is returned by the API instead of made twice; any change, or a finished booking, starts a new one.
 */
export function useAttemptKey() {
  const attempt = useRef({ payload: "", key: "" });
  return {
    keyFor(body: unknown) {
      const payload = JSON.stringify(body);
      if (attempt.current.payload !== payload) {
        attempt.current = { payload, key: newKey() };
      }
      return attempt.current.key;
    },
    finish() {
      attempt.current = { payload: "", key: "" };
    },
  };
}
