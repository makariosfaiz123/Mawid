namespace Mawid.Application.Common;

/// <summary>Catalog of every error the application can return. Codes are part of the public API.</summary>
public static class Errors
{
    public static Error Validation(IReadOnlyDictionary<string, string[]> errors) => new(
        "validation_failed", "One or more validation errors occurred.", ErrorKind.Validation, Errors: errors);

    public static Error Validation(string field, string message) =>
        Validation(new Dictionary<string, string[]> { [field] = [message] });

    public static Error Unauthorized() => new(
        "unauthorized", "Authentication is required.", ErrorKind.Unauthorized);

    public static Error InvalidCredentials() => new(
        "invalid_credentials", "Invalid email or password.", ErrorKind.Unauthorized);

    public static Error RefreshTokenInvalid() => new(
        "refresh_token_invalid", "The refresh token is invalid or expired.", ErrorKind.Unauthorized);

    public static Error ResetTokenInvalid() => new(
        "reset_token_invalid", "The reset link is invalid or expired.", ErrorKind.Unprocessable,
        "Request a new password reset email.");

    public static Error Forbidden(string detail = "You are not allowed to perform this action.") => new(
        "forbidden", "Access is forbidden.", ErrorKind.Forbidden, detail);

    public static Error BusinessRequired() => new(
        "forbidden", "Access is forbidden.", ErrorKind.Forbidden, "Create your business before using this endpoint.");

    public static Error InvalidManageToken() => new(
        "invalid_token", "The manage token is invalid.", ErrorKind.Forbidden);

    public static Error NotFound(string what = "resource") => new(
        "not_found", "The requested resource was not found.", ErrorKind.NotFound, $"The {what} does not exist.");

    public static Error SlotTaken() => new(
        "slot_taken", "The selected time is no longer available.", ErrorKind.Conflict,
        "Another booking took this slot. Please choose another time.");

    public static Error ConcurrencyConflict() => new(
        "concurrency_conflict", "The record was modified by someone else.", ErrorKind.Conflict,
        "Reload the data and try again.");

    public static Error SlugTaken() => new(
        "slug_taken", "This address is already taken.", ErrorKind.Conflict, "Choose a different slug.");

    public static Error EmailTaken() => new(
        "email_taken", "An account with this email already exists.", ErrorKind.Conflict);

    public static Error BusinessAlreadyExists() => new(
        "business_already_exists", "You already have a business.", ErrorKind.Conflict);

    public static Error JobAlreadyRunning() => new(
        "job_already_running", "A job run is already in progress.", ErrorKind.Conflict);

    public static Error BusinessInactive() => new(
        "business_inactive", "This business is not accepting bookings.", ErrorKind.Unprocessable);

    public static Error OutsideBookingWindow() => new(
        "outside_booking_window", "The selected time is outside the allowed booking window.", ErrorKind.Unprocessable,
        "Pick a later time within the booking window.");

    public static Error StaffNotOfferingService() => new(
        "staff_not_offering_service", "The selected staff member does not offer this service.", ErrorKind.Unprocessable);

    public static Error TooManyUpcomingBookings() => new(
        "too_many_upcoming_bookings", "Too many upcoming bookings for this phone number.", ErrorKind.Unprocessable);

    public static Error CancellationWindowClosed() => new(
        "cancellation_window_closed", "The cancellation window has closed.", ErrorKind.Unprocessable,
        "Please contact the business to cancel.");

    public static Error InvalidStatusTransition(string detail) => new(
        "invalid_status_transition", "This status change is not allowed.", ErrorKind.Unprocessable, detail);

    public static Error HasUpcomingAppointments() => new(
        "has_upcoming_appointments", "There are upcoming confirmed appointments.", ErrorKind.Unprocessable,
        "Cancel or complete the upcoming appointments first.");

    public static Error IdempotencyKeyReuse() => new(
        "idempotency_key_reuse", "The Idempotency-Key was already used with a different request.", ErrorKind.Unprocessable);

    public static Error AccountLocked() => new(
        "account_locked", "The account is temporarily locked.", ErrorKind.Locked,
        "Too many failed sign-in attempts. Try again in a few minutes.");
}
