using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;

namespace Mawid.Application.Services;

public interface IStaffManagementService
{
    Task<Result<IReadOnlyList<StaffDto>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<StaffDto>> CreateAsync(UpsertStaffRequest request, CancellationToken cancellationToken);

    Task<Result<StaffDto>> UpdateAsync(Guid id, UpsertStaffRequest request, CancellationToken cancellationToken);

    Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<StaffDto>> SetServicesAsync(Guid id, SetStaffServicesRequest request, CancellationToken cancellationToken);

    Task<Result<WorkingHoursDto>> GetWorkingHoursAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<WorkingHoursDto>> ReplaceWorkingHoursAsync(
        Guid id, ReplaceWorkingHoursRequest request, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<TimeOffDto>>> ListTimeOffAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<TimeOffCreatedDto>> AddTimeOffAsync(
        Guid id, CreateTimeOffRequest request, CancellationToken cancellationToken);

    Task<Result> DeleteTimeOffAsync(Guid timeOffId, CancellationToken cancellationToken);
}

public sealed class StaffManagementService(
    IStaffRepository staffRepository,
    IServiceRepository services,
    IAppointmentRepository appointments,
    IUnitOfWork unitOfWork,
    ICurrentBusinessAccessor currentBusiness,
    AppointmentNotifications notifications,
    TimeProvider clock) : IStaffManagementService
{
    private const int MaxNotifiedDays = 62;

    private static readonly UpsertStaffRequestValidator StaffValidator = new();
    private static readonly SetStaffServicesRequestValidator ServicesValidator = new();
    private static readonly ReplaceWorkingHoursRequestValidator HoursValidator = new();
    private static readonly CreateTimeOffRequestValidator TimeOffValidator = new();

    public async Task<Result<IReadOnlyList<StaffDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        var items = await staffRepository.ListAsync(business.Value.Id, includeInactive: true, cancellationToken);
        return items.Select(s => s.ToDto()).ToList();
    }

    public async Task<Result<StaffDto>> CreateAsync(UpsertStaffRequest request, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        if (StaffValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var sortOrder = request.SortOrder ?? await staffRepository.NextSortOrderAsync(business.Value.Id, cancellationToken);
        var staff = Staff.Create(
            business.Value.Id, request.Name!.Trim(), Normalize(request.Phone), sortOrder, clock.UtcNowSeconds());
        if (request.IsActive == false)
        {
            staff.Archive();
        }

        staffRepository.Add(staff);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return staff.ToDto();
    }

    public async Task<Result<StaffDto>> UpdateAsync(Guid id, UpsertStaffRequest request, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (StaffValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var isActive = request.IsActive ?? staff!.IsActive;
        if (staff!.IsActive && !isActive
            && await appointments.HasUpcomingConfirmedForStaffAsync(staff.Id, clock.UtcNowSeconds(), cancellationToken))
        {
            return Errors.HasUpcomingAppointments();
        }

        staff.Update(request.Name!.Trim(), Normalize(request.Phone), request.SortOrder, isActive);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return staff.ToDto();
    }

    public async Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (!staff!.IsActive)
        {
            return Result.Success();
        }

        if (await appointments.HasUpcomingConfirmedForStaffAsync(staff.Id, clock.UtcNowSeconds(), cancellationToken))
        {
            return Errors.HasUpcomingAppointments();
        }

        staff.Archive();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<StaffDto>> SetServicesAsync(
        Guid id, SetStaffServicesRequest request, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (ServicesValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var wanted = request.ServiceIds!.Distinct().ToList();
        var owned = (await services.ListAsync(staff!.BusinessId, includeInactive: true, cancellationToken))
            .Select(s => s.Id)
            .ToHashSet();
        if (wanted.Any(serviceId => !owned.Contains(serviceId)))
        {
            return Errors.NotFound("service");
        }

        staff.SetServices(wanted);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is ConcurrencyConflictException or UniqueConstraintViolationException)
        {
            // A parallel request added or removed the same links.
            unitOfWork.DiscardChanges();
            return Errors.ConcurrencyConflict();
        }

        return staff.ToDto();
    }

    public async Task<Result<WorkingHoursDto>> GetWorkingHoursAsync(Guid id, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        return await ReadHoursAsync(staff!.Id, cancellationToken);
    }

    public async Task<Result<WorkingHoursDto>> ReplaceWorkingHoursAsync(
        Guid id, ReplaceWorkingHoursRequest request, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (HoursValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var hours = request.Intervals!
            .Select(i => WorkingHour.Create(
                staff!.Id,
                (DayOfWeek)i.DayOfWeek!.Value,
                TimeOnly.ParseExact(i.Start!, "HH:mm"),
                TimeOnly.ParseExact(i.End!, "HH:mm")))
            .ToList();

        await staffRepository.ReplaceWorkingHoursAsync(staff!.Id, hours, cancellationToken);
        return await ReadHoursAsync(staff.Id, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<TimeOffDto>>> ListTimeOffAsync(Guid id, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var items = await staffRepository.ListTimeOffAsync(staff!.Id, cancellationToken);
        return items.OrderBy(t => t.StartDate).Select(t => t.ToDto()).ToList();
    }

    public async Task<Result<TimeOffCreatedDto>> AddTimeOffAsync(
        Guid id, CreateTimeOffRequest request, CancellationToken cancellationToken)
    {
        var (staff, error) = await LoadAsync(id, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (TimeOffValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        var zone = BusinessTime.GetZone(business.Value.TimeZoneId);
        var timeOff = TimeOff.Create(staff!.Id, request.StartDate!.Value, request.EndDate!.Value, Normalize(request.Reason));
        staffRepository.AddTimeOff(timeOff);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var conflicts = await appointments.GetUpcomingConfirmedIdsAsync(
            staff.Id,
            BusinessTime.StartOfDayUtc(timeOff.StartDate, zone),
            BusinessTime.EndOfDayUtc(timeOff.EndDate, zone),
            clock.UtcNowSeconds(),
            cancellationToken);

        await notifications.SlotsChangedForDatesAsync(business.Value, staff.Id, DatesOf(timeOff), cancellationToken);
        return new TimeOffCreatedDto(timeOff.ToDto(), conflicts);
    }

    public async Task<Result> DeleteTimeOffAsync(Guid timeOffId, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        var timeOff = await staffRepository.GetTimeOffAsync(business.Value.Id, timeOffId, cancellationToken);
        if (timeOff is null)
        {
            return Errors.NotFound("time-off entry");
        }

        staffRepository.RemoveTimeOff(timeOff);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // A parallel request already deleted it: the goal is met.
            unitOfWork.DiscardChanges();
            return Result.Success();
        }

        await notifications.SlotsChangedForDatesAsync(business.Value, timeOff.StaffId, DatesOf(timeOff), cancellationToken);
        return Result.Success();
    }

    private async Task<(Staff? Staff, Error? Error)> LoadAsync(Guid id, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return (null, business.Error);
        }

        var staff = await staffRepository.GetAsync(business.Value.Id, id, cancellationToken);
        return staff is null ? (null, Errors.NotFound("staff member")) : (staff, null);
    }

    private async Task<WorkingHoursDto> ReadHoursAsync(Guid staffId, CancellationToken cancellationToken)
    {
        var hours = await staffRepository.GetWorkingHoursAsync([staffId], cancellationToken);
        return new WorkingHoursDto(hours
            .OrderBy(h => h.DayOfWeek)
            .ThenBy(h => h.StartTime)
            .Select(h => new WorkingIntervalDto((int)h.DayOfWeek, Mapping.FormatTime(h.StartTime), Mapping.FormatTime(h.EndTime)))
            .ToList());
    }

    private static IEnumerable<DateOnly> DatesOf(TimeOff timeOff)
    {
        var count = Math.Min(timeOff.EndDate.DayNumber - timeOff.StartDate.DayNumber + 1, MaxNotifiedDays);
        return Enumerable.Range(0, count).Select(timeOff.StartDate.AddDays);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
