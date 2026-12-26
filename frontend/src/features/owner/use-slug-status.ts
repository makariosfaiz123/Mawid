"use client";

import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { apiClient, unwrap } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";
import { slugProblem, type SlugProblem } from "./slug";

export type SlugStatus =
  "empty" | "checking" | "free" | "taken" | "unknown" | SlugProblem;

/**
 * Whether an address looks free. The API has no such question, so this asks for the public page: "not found" means it
 * is probably free. Creating the business gives the final answer.
 */
export function useSlugStatus(slug: string): SlugStatus {
  const [settled, setSettled] = useState(slug);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(slug), 450);
    return () => clearTimeout(timer);
  }, [slug]);

  const problem = slug === "" ? null : slugProblem(slug);
  const taken = useQuery({
    queryKey: ["slug", settled],
    queryFn: async ({ signal }) => {
      try {
        await unwrap(
          apiClient.GET("/api/v1/public/businesses/{slug}", {
            params: { path: { slug: settled } },
            signal,
          }),
        );
        return true;
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return false;
        throw error;
      }
    },
    enabled: slugProblem(settled) === null,
  });

  if (slug === "") return "empty";
  if (problem) return problem;
  if (settled !== slug || taken.isPending) return "checking";
  if (taken.isError) return "unknown";
  return taken.data ? "taken" : "free";
}
