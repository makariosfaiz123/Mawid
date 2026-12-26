/** A failed API call. `code` is the stable code from the API, or one of the two client-side codes. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    /** Validation messages by field, present only for `validation_failed`. */
    readonly fields: Readonly<Record<string, readonly string[]>> = {},
  ) {
    super(`${status} ${code}`);
    this.name = "ApiError";
  }

  /** Worth sending the same request again: the server was unreachable, asleep or failed. */
  get isTransient() {
    return this.status === 0 || this.status >= 500;
  }
}

export const NETWORK_ERROR = "network_error";
export const UNEXPECTED_ERROR = "unexpected_error";

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null;

export function toApiError(status: number, body: unknown): ApiError {
  const problem = isRecord(body) ? body : {};
  const code =
    typeof problem.code === "string" ? problem.code : UNEXPECTED_ERROR;
  const fields = isRecord(problem.errors)
    ? (problem.errors as Record<string, string[]>)
    : {};
  return new ApiError(status, code, fields);
}
