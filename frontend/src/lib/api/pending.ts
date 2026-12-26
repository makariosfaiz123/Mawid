/**
 * Tracks API calls made by the browser. The free host sleeps when idle, so a call that takes longer than a few
 * seconds most likely means the server is starting; the banner uses this to explain the wait.
 */
const SLOW_AFTER_MS = 3000;

let slowCalls = 0;
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((listener) => listener());

export async function trackPending<T>(call: () => Promise<T>): Promise<T> {
  let slow = false;
  const timer = setTimeout(() => {
    slow = true;
    slowCalls++;
    notify();
  }, SLOW_AFTER_MS);

  try {
    return await call();
  } finally {
    clearTimeout(timer);
    if (slow) {
      slowCalls--;
      notify();
    }
  }
}

export const isServerSlow = () => slowCalls > 0;

export function subscribeToPending(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}
