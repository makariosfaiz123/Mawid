using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;

namespace Mawid.Application.Services;

public interface IDashboardService
{
    Task<Result<DashboardSummaryDto>> GetSummaryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken);
}

public sealed class DashboardService(
    IAppointmentRepository appointments,
    ICurrentBusinessAccessor currentBusiness,
    TimeProvider clock) : IDashboardService
{
    public const int MaxRangeDays = 92;

    public async Task<Result<DashboardSummaryDto>> GetSummaryAsync(
        DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        if (Rules.CheckDates(("from", from), ("to", to)) is { } unsupported)
        {
            return unsupported;
        }

        var zone = BusinessTime.GetZone(business.Value.TimeZoneId);
        var now = clock.UtcNowSeconds();
        var today = BusinessTime.Today(now, zone);

        // Default range: the current month in the business time zone.
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? (from is null ? start.AddMonths(1).AddDays(-1) : start.AddDays(30));

        if (end < start)
        {
            return Errors.Validation("to", "'to' must not be before 'from'.");
        }

        if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays)
        {
            return Errors.Validation("to", $"The range must not exceed {MaxRangeDays} days.");
        }

        var stats = await appointments.GetDashboardStatsAsync(
            business.Value.Id,
            BusinessTime.StartOfDayUtc(start, zone),
            BusinessTime.EndOfDayUtc(end, zone),
            now,
            BusinessTime.EndOfDayUtc(today, zone),
            cancellationToken);

        return new DashboardSummaryDto(
            start,
            end,
            new DashboardTotalsDto(stats.Confirmed, stats.Completed, stats.Cancelled, stats.NoShow),
            stats.RevenueCompleted,
            stats.UpcomingToday,
            stats.Next7Days,
            stats.ByService.Select(s => new ServiceCountDto(s.Id, s.Name, s.Count)).ToList(),
            stats.ByStaff.Select(s => new StaffCountDto(s.Id, s.Name, s.Count)).ToList());
    }
}
