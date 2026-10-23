using Mawid.Domain.ValueObjects;
using NodaTime;

namespace Mawid.Domain.Scheduling;

/// <param name="TimeZone">Business time zone.</param>
/// <param name="Date">Business-local date being computed.</param>
/// <param name="Now">Current instant (injected, never read from a clock here).</param>
/// <param name="DurationMinutes">Service duration; a positive multiple of 15.</param>
/// <param name="Intervals">The staff member's working intervals for <paramref name="Date"/>'s weekday.</param>
/// <param name="IsTimeOff">The date falls inside a time-off range.</param>
/// <param name="OccupiedSlotStarts">15-minute cell starts already taken for this staff member.</param>
/// <param name="MinNoticeMinutes"><c>null</c> bypasses the minimum-notice rule (owner manual booking).</param>
/// <param name="MaxAdvanceDays"><c>null</c> bypasses the maximum-advance rule (owner manual booking).</param>
public sealed record SlotRequest(
    DateTimeZone TimeZone,
    LocalDate Date,
    Instant Now,
    int DurationMinutes,
    IReadOnlyList<TimeInterval> Intervals,
    bool IsTimeOff,
    IReadOnlySet<Instant> OccupiedSlotStarts,
    int? MinNoticeMinutes,
    int? MaxAdvanceDays);

/// <summary>Pure availability function: no I/O, no clock.</summary>
public static class SlotCalculator
{
    private static readonly Duration Step = Duration.FromMinutes(Entities.Service.SlotMinutes);

    public static IReadOnlyList<Instant> Calculate(SlotRequest request)
    {
        if (request.DurationMinutes <= 0 || request.DurationMinutes % Entities.Service.SlotMinutes != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Duration must be a positive multiple of 15 minutes.");
        }

        if (request.IsTimeOff || request.Intervals.Count == 0)
        {
            return [];
        }

        var zone = request.TimeZone;
        if (request.MaxAdvanceDays is { } maxAdvance)
        {
            var today = request.Now.InZone(zone).Date;
            if (request.Date > today.PlusDays(maxAdvance))
            {
                return [];
            }
        }

        Instant? notBefore = request.MinNoticeMinutes is { } minNotice
            ? request.Now + Duration.FromMinutes(minNotice)
            : null;

        var length = Duration.FromMinutes(request.DurationMinutes);
        var cells = request.DurationMinutes / Entities.Service.SlotMinutes;
        var candidates = new SortedSet<Instant>();

        foreach (var interval in request.Intervals)
        {
            var start = zone.AtLeniently(request.Date + LocalTime.FromTimeOnly(interval.Start)).ToInstant();
            var end = zone.AtLeniently(request.Date + LocalTime.FromTimeOnly(interval.End)).ToInstant();
            if (end <= start)
            {
                continue;
            }

            for (var t = start; t + length <= end; t += Step)
            {
                if (notBefore.HasValue && t < notBefore.Value)
                {
                    continue;
                }

                if (IsFree(request.OccupiedSlotStarts, t, cells))
                {
                    candidates.Add(t);
                }
            }
        }

        return [.. candidates];
    }

    private static bool IsFree(IReadOnlySet<Instant> occupied, Instant start, int cells)
    {
        for (var k = 0; k < cells; k++)
        {
            if (occupied.Contains(start + Step * k))
            {
                return false;
            }
        }

        return true;
    }
}
