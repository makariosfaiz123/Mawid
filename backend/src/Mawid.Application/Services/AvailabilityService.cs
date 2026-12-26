using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;
using Mawid.Domain.ValueObjects;

namespace Mawid.Application.Services;

public interface IAvailabilityService
{
    Task<Result<AvailabilityDaysDto>> GetDaysAsync(
        string slug, Guid serviceId, Guid? staffId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken);

    Task<Result<AvailabilitySlotsDto>> GetSlotsAsync(
        string slug, Guid serviceId, Guid? staffId, DateOnly? date, CancellationToken cancellationToken);
}

public sealed class AvailabilityService(
    IBusinessRepository businesses,
    IServiceRepository services,
    IStaffRepository staffRepository,
    AvailabilityEngine engine) : IAvailabilityService
{
    public const int MaxRangeDays = 62;

    public async Task<Result<AvailabilityDaysDto>> GetDaysAsync(
        string slug, Guid serviceId, Guid? staffId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        if (from is null || to is null)
        {
            return Errors.Validation("from", "Both 'from' and 'to' dates are required.");
        }

        if (Rules.CheckDates(("from", from), ("to", to)) is { } unsupported)
        {
            return unsupported;
        }

        if (to < from)
        {
            return Errors.Validation("to", "'to' must not be before 'from'.");
        }

        if (to.Value.DayNumber - from.Value.DayNumber + 1 > MaxRangeDays)
        {
            return Errors.Validation("to", $"The range must not exceed {MaxRangeDays} days.");
        }

        var context = await LoadAsync(slug, serviceId, staffId, cancellationToken);
        if (context.Error is not null)
        {
            return context.Error;
        }

        var (business, service, staff) = (context.Business!, context.Service!, context.Staff!);
        if (!business.IsActive)
        {
            return new AvailabilityDaysDto([]);
        }

        var availability = await engine.ComputeAsync(
            business, service.DurationMinutes, staff, from.Value, to.Value, bypassBookingWindow: false, cancellationToken);

        var days = availability
            .GroupBy(a => a.Date)
            .OrderBy(g => g.Key)
            .Select(g => new AvailableDayDto(g.Key, g.SelectMany(a => a.Starts).Distinct().Count()))
            .ToList();
        return new AvailabilityDaysDto(days);
    }

    public async Task<Result<AvailabilitySlotsDto>> GetSlotsAsync(
        string slug, Guid serviceId, Guid? staffId, DateOnly? date, CancellationToken cancellationToken)
    {
        if (date is null)
        {
            return Errors.Validation("date", "The 'date' is required.");
        }

        if (Rules.CheckDates(("date", date)) is { } unsupported)
        {
            return unsupported;
        }

        var context = await LoadAsync(slug, serviceId, staffId, cancellationToken);
        if (context.Error is not null)
        {
            return context.Error;
        }

        var (business, service, staff) = (context.Business!, context.Service!, context.Staff!);
        if (!business.IsActive)
        {
            return new AvailabilitySlotsDto(date.Value, business.TimeZoneId, []);
        }

        var availability = await engine.ComputeAsync(
            business, service.DurationMinutes, staff, date.Value, date.Value, bypassBookingWindow: false, cancellationToken);

        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var slots = availability
            .SelectMany(a => a.Starts)
            .Distinct()
            .Order()
            .Select(start =>
            {
                var utc = BusinessTime.ToUtc(start);
                return new SlotDto(utc, Mapping.FormatTime(BusinessTime.ToLocal(utc, zone).Time));
            })
            .ToList();
        return new AvailabilitySlotsDto(date.Value, business.TimeZoneId, slots);
    }

    private async Task<LoadedContext> LoadAsync(
        string slug, Guid serviceId, Guid? staffId, CancellationToken cancellationToken)
    {
        if (!SlugRules.IsValidFormat(slug))
        {
            return new LoadedContext(Errors.NotFound("business"));
        }

        var business = await businesses.GetBySlugAsync(slug, cancellationToken);
        if (business is null)
        {
            return new LoadedContext(Errors.NotFound("business"));
        }

        var service = (await services.GetActiveByIdsAsync(business.Id, [serviceId], cancellationToken)).FirstOrDefault();
        if (service is null)
        {
            return new LoadedContext(Errors.NotFound("service"));
        }

        var eligible = await staffRepository.ListEligibleAsync(business.Id, serviceId, staffId, cancellationToken);
        if (staffId is not null && eligible.Count == 0)
        {
            var requested = await staffRepository.GetAsync(business.Id, staffId.Value, cancellationToken);
            return new LoadedContext(requested is { IsActive: true }
                ? Errors.StaffNotOfferingService()
                : Errors.NotFound("staff member"));
        }

        return new LoadedContext(null, business, service, eligible);
    }

    private sealed record LoadedContext(
        Error? Error, Business? Business = null, Service? Service = null, IReadOnlyList<Staff>? Staff = null);
}
