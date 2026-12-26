"use client";

import { createContext, useContext } from "react";
import type { Me } from "@/lib/api/owner";

type Owner = { user: Me["user"]; business: NonNullable<Me["business"]> };

export const OwnerContext = createContext<Owner | null>(null);

/** The signed-in owner and their business. Only for pages inside the dashboard, which always have both. */
export function useOwner(): Owner {
  const owner = useContext(OwnerContext);
  if (!owner) throw new Error("useOwner is only available in the dashboard.");
  return owner;
}
