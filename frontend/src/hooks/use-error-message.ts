"use client";

import { useTranslations } from "next-intl";
import { ApiError, UNEXPECTED_ERROR } from "@/lib/api/errors";

/** Turns an API error code into a sentence in the visitor's language. The API's own English text is never shown. */
export function useErrorMessage() {
  const t = useTranslations("errors");
  return (error: unknown) => {
    const code = error instanceof ApiError ? error.code : UNEXPECTED_ERROR;
    return t.has(code as Parameters<typeof t.has>[0])
      ? t(code as Parameters<typeof t>[0])
      : t(UNEXPECTED_ERROR);
  };
}
