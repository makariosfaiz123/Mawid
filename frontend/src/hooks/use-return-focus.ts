"use client";

import { useRef } from "react";

type Handler = (event: Event) => void;

/**
 * Gives the focus back to whatever had it when a dialog opened. Radix does this only for dialogs with their own
 * trigger; ours are mostly opened from code or from the address, and would leave the focus nowhere.
 */
export function useReturnFocus(props: {
  onOpenAutoFocus?: Handler;
  onCloseAutoFocus?: Handler;
}) {
  const opener = useRef<Element | null>(null);
  return {
    onOpenAutoFocus: (event: Event) => {
      opener.current = document.activeElement;
      props.onOpenAutoFocus?.(event);
    },
    onCloseAutoFocus: (event: Event) => {
      props.onCloseAutoFocus?.(event);
      const target = opener.current;
      if (
        event.defaultPrevented ||
        !(target instanceof HTMLElement) ||
        !target.isConnected ||
        target === document.body
      ) {
        return;
      }
      event.preventDefault();
      target.focus();
    },
  };
}
