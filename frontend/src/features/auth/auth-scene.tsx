"use client";

import {
  createContext,
  useContext,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { Street, type StreetSigns } from "@/features/street/street";

const OpenShops = createContext<() => void>(() => undefined);

/** Rolls the shutters of the street up: the owner is in, and the working day starts. */
export const useOpenShops = () => useContext(OpenShops);

/** The street before opening time, behind the sign-in and sign-up cards. */
export function AuthScene({
  signs,
  children,
}: {
  signs: StreetSigns;
  children: ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const openShops = useMemo(() => () => setOpen(true), []);

  return (
    <div
      data-tone="auto"
      data-shutters={open ? "open" : "shut"}
      className="shop-sky relative isolate flex flex-1 flex-col overflow-clip"
    >
      <Street
        signs={signs}
        className="absolute inset-x-0 bottom-0 -z-10 h-[13rem] w-full sm:h-[19rem]"
      />
      <main
        id="content"
        className="flex flex-1 flex-col items-center justify-center px-4 pt-4 pb-40 sm:pt-8 sm:pb-56"
      >
        <OpenShops value={openShops}>{children}</OpenShops>
      </main>
    </div>
  );
}
