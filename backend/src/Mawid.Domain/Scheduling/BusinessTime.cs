using NodaTime;

namespace Mawid.Domain.Scheduling;

/// <summary>Conversions between stored UTC instants and business-local wall-clock time.</summary>
public static class BusinessTime
{
    public static bool IsValidTimeZone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && DateTimeZoneProviders.Tzdb.GetZoneOrNull(id) is not null;

    public static DateTimeZone GetZone(string id) => DateTimeZoneProviders.Tzdb[id];

    public static Instant ToInstant(DateTime utc) =>
        Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc));

    public static DateTime ToUtc(Instant instant) => instant.ToDateTimeUtc();

    public static (DateOnly Date, TimeOnly Time) ToLocal(DateTime utc, DateTimeZone zone)
    {
        var local = ToInstant(utc).InZone(zone).LocalDateTime;
        return (local.Date.ToDateOnly(), local.TimeOfDay.ToTimeOnly());
    }

    public static DateOnly LocalDateOf(DateTime utc, DateTimeZone zone) => ToLocal(utc, zone).Date;

    public static DateOnly Today(DateTime nowUtc, DateTimeZone zone) => LocalDateOf(nowUtc, zone);

    /// <summary>UTC instant at which the given business-local date starts.</summary>
    public static DateTime StartOfDayUtc(DateOnly date, DateTimeZone zone) =>
        zone.AtStartOfDay(LocalDate.FromDateOnly(date)).ToInstant().ToDateTimeUtc();

    /// <summary>Exclusive upper bound (UTC) of the given business-local date.</summary>
    public static DateTime EndOfDayUtc(DateOnly date, DateTimeZone zone) => StartOfDayUtc(date.AddDays(1), zone);
}
