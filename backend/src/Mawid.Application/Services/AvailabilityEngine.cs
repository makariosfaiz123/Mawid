using Mawid.Application.Common;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;
using Mawid.Domain.ValueObjects;
using NodaTime;

namespace Mawid.Application.Services;

public sealed record StaffAvailability(DateOnly Date, Guid StaffId, IReadOnlyList<Instant> Starts);

/// <summary>
/// Loads the inputs of <see cref="SlotCalculator"/> in three queries for a whole date range and runs it per staff
/// member and date. Shared by the availability endpoints and the booking use case.
/// </summary>
public sealed class AvailabilityEngine(
    IStaffRepository staffRepository,
    IAppointmentRepository appointments,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<StaffAvailability>> ComputeAsync(
        Business business,
        int durationMinutes,
        IReadOnlyList<Staff> staff,
        DateOnly from,
        DateOnly to,
        bool bypassBookingWindow,
        CancellationToken cancellationToken)
    {
        if (staff.Count == 0)
        {
            return [];
        }

        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var staffIds = staff.Select(s => s.Id).ToList();

        var workingHours = (await staffRepository.GetWorkingHoursAsync(staffIds, cancellationToken))
            .ToLookup(h => (h.StaffId, h.DayOfWeek));
        var timeOffs = (await staffRepository.GetTimeOffsAsync(staffIds, from, to, cancellationToken))
            .ToLookup(t => t.StaffId);
        var slots = await appointments.GetSlotsAsync(
            staffIds,
            BusinessTime.StartOfDayUtc(from, zone),
            BusinessTime.EndOfDayUtc(to, zone),
            cancellationToken);

        var occupied = slots
            .GroupBy(s => s.StaffId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlySet<Instant>)g.Select(s => BusinessTime.ToInstant(s.SlotStartUtc)).ToHashSet());
        IReadOnlySet<Instant> none = new HashSet<Instant>();

        var now = Instant.FromDateTimeUtc(clock.UtcNowSeconds());
        int? minNotice = bypassBookingWindow ? null : business.MinNoticeMinutes;
        int? maxAdvance = bypassBookingWindow ? null : business.MaxAdvanceDays;

        var results = new List<StaffAvailability>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var localDate = LocalDate.FromDateOnly(date);
            foreach (var member in staff)
            {
                var intervals = workingHours[(member.Id, date.DayOfWeek)]
                    .Select(h => new TimeInterval(h.StartTime, h.EndTime))
                    .ToList();
                var isTimeOff = timeOffs[member.Id].Any(t => t.Covers(date));

                var starts = SlotCalculator.Calculate(new SlotRequest(
                    zone,
                    localDate,
                    now,
                    durationMinutes,
                    intervals,
                    isTimeOff,
                    occupied.GetValueOrDefault(member.Id, none),
                    minNotice,
                    maxAdvance));

                if (starts.Count > 0)
                {
                    results.Add(new StaffAvailability(date, member.Id, starts));
                }
            }
        }

        return results;
    }
}
