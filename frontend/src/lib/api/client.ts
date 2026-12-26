import createClient from "openapi-fetch";
import { API_BASE_URL } from "@/lib/env";
import { ApiError, NETWORK_ERROR, toApiError } from "./errors";
import { trackPending } from "./pending";
import type { components, paths } from "./schema";

export type Schemas = components["schemas"];

/** Typed client for the Mawid API. Wrap every call in `unwrap` to get the data or an `ApiError`. */
export const apiClient = createClient<paths>({
  baseUrl: API_BASE_URL,
  fetch: (request) =>
    typeof window === "undefined"
      ? fetch(request)
      : trackPending(() => fetch(request)),
});

type Result<T> = { data?: T; error?: unknown; response: Response };

export async function unwrap<T>(call: Promise<Result<T>>): Promise<T> {
  let result: Result<T>;
  try {
    result = await call;
  } catch (error) {
    if (error instanceof DOMException && error.name === "AbortError") {
      throw error;
    }
    throw new ApiError(0, NETWORK_ERROR);
  }

  if (!result.response.ok || result.data === undefined) {
    throw toApiError(result.response.status, result.error);
  }
  return result.data;
}
