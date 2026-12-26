import { cache } from "react";
import { API_BASE_URL } from "@/lib/env";
import { toApiError } from "./errors";
import type { Business } from "./public";

/** Marks cached business details, so that a change made by an owner can clear them at once. */
export const BUSINESS_TAG = "business";

/**
 * Business details for server rendering, or null when the address is unknown. Briefly cached so that visitors do not
 * each wake the API; availability is always read live by the browser.
 */
export const getBusiness = cache(
  async (slug: string): Promise<Business | null> => {
    const response = await fetch(
      `${API_BASE_URL}/api/v1/public/businesses/${encodeURIComponent(slug)}`,
      { next: { revalidate: 30, tags: [BUSINESS_TAG] } },
    );
    if (response.status === 404 || response.status === 400) {
      return null;
    }
    if (!response.ok) {
      throw toApiError(
        response.status,
        await response.json().catch(() => null),
      );
    }
    return response.json();
  },
);
