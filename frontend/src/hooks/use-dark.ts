import { useSyncExternalStore } from "react";

export const isDark = () => document.documentElement.classList.contains("dark");

function subscribe(onChange: () => void) {
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["class"],
  });
  return () => observer.disconnect();
}

/** Whether the visitor is looking at the dark theme. The server always renders the light one. */
export const useDark = () =>
  useSyncExternalStore(subscribe, isDark, () => false);
