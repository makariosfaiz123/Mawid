namespace Mawid.Domain;

/// <summary>Raised by the unit of work when a unique index or primary key rejects a write.</summary>
public sealed class UniqueConstraintViolationException(string constraintName, Exception inner)
    : Exception($"Unique constraint '{constraintName}' was violated.", inner)
{
    public string ConstraintName { get; } = constraintName;
}

/// <summary>Raised by the unit of work when an optimistic-concurrency check (RowVersion) fails.</summary>
public sealed class ConcurrencyConflictException(Exception inner)
    : Exception("The record was modified by another request.", inner);

/// <summary>Names of constraints the application reacts to. Must match the EF configuration.</summary>
public static class ConstraintNames
{
    public const string AppointmentSlotsPrimaryKey = "PK_AppointmentSlots";
    public const string AppointmentIdempotencyKey = "UX_Appointments_Business_IdempotencyKey";
    public const string BusinessSlug = "IX_Businesses_Slug";
    public const string BusinessOwner = "IX_Businesses_OwnerUserId";
}
