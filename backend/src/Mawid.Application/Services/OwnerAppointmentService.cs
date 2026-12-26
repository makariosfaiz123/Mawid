using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;

namespace Mawid.Application.Services;

public interface IOwnerAppointmentService
{
    Task<Result<PagedResult<OwnerAppointmentDto>>> ListAsync(
        OwnerAppointmentListQuery query, CancellationToken cancellationToken);

    Task<Result<OwnerAppointmentDto>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<OwnerAppointmentDto>> CancelAsync(
        Guid id, CancelAppointmentRequest? request, CancellationToken cancellationToken);

    Task<Result<OwnerAppointmentDto>> CompleteAsync(
        Guid id, AppointmentActionRequest? request, CancellationToken cancellationToken);

    Task<Result<OwnerAppointmentDto>> MarkNoShowAsync(
        Guid id, AppointmentActionRequest? request, CancellationToken cancellationToken);
}

public sealed class OwnerAppointmentService(
    IAppointmentRepository appointments,
    IOutboxRepository outbox,
    IUnitOfWork unitOfWork,
    IManageTokenService manageTokens,
    ICurrentBusinessAccessor currentBusiness,
    AppointmentNotifications notifications,
    TimeProvider clock) : IOwnerAppointmentService
{
    public const int MaxRangeDays = 92;
    public const int MaxPageSize = 100;
    public const int DefaultPageSize = 20;
    public const int MaxPage = 100_000;

    private static readonly CancelAppointmentRequestValidator CancelValidator = new();
    private static readonly AppointmentActionRequestValidator ActionValidator = new();

    public async Task<Result<PagedResult<OwnerAppointmentDto>>> ListAsync(
        OwnerAppointmentListQuery query, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        if (query.From is null || query.To is null)
        {
            return Errors.Validation("from", "Both 'from' and 'to' dates are required.");
        }

        if (Rules.CheckDates(("from", query.From), ("to", query.To)) is { } unsupported)
        {
            return unsupported;
        }

        if (query.To < query.From)
        {
            return Errors.Validation("to", "'to' must not be before 'from'.");
        }

        if (query.To.Value.DayNumber - query.From.Value.DayNumber + 1 > MaxRangeDays)
        {
            return Errors.Validation("to", $"The range must not exceed {MaxRangeDays} days.");
        }

        var page = query.Page ?? 1;
        var pageSize = query.PageSize ?? DefaultPageSize;
        if (page is < 1 or > MaxPage)
        {
            return Errors.Validation("page", $"Page must be between 1 and {MaxPage}.");
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            return Errors.Validation("pageSize", $"Page size must be between 1 and {MaxPageSize}.");
        }

        var zone = BusinessTime.GetZone(business.Value.TimeZoneId);
        var (items, total) = await appointments.ListAsync(
            new AppointmentQuery(
                business.Value.Id,
                BusinessTime.StartOfDayUtc(query.From.Value, zone),
                BusinessTime.EndOfDayUtc(query.To.Value, zone),
                query.StaffId,
                query.Status,
                page,
                pageSize),
            cancellationToken);

        return new PagedResult<OwnerAppointmentDto>(
            items.Select(a => a.ToOwnerDto(zone)).ToList(), page, pageSize, total);
    }

    public async Task<Result<OwnerAppointmentDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(id, cancellationToken);
        return loaded.Error is not null
            ? loaded.Error
            : loaded.Appointment!.ToOwnerDto(BusinessTime.GetZone(loaded.Business!.TimeZoneId));
    }

    public async Task<Result<OwnerAppointmentDto>> CancelAsync(
        Guid id, CancelAppointmentRequest? request, CancellationToken cancellationToken)
    {
        request ??= new CancelAppointmentRequest(null, null);
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.Error is not null)
        {
            return loaded.Error;
        }

        if (CancelValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var (appointment, business) = (loaded.Appointment!, loaded.Business!);
        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var now = clock.UtcNowSeconds();

        // Cancelling twice as the same actor is idempotent.
        if (appointment.Status == AppointmentStatus.CancelledByOwner)
        {
            return appointment.ToOwnerDto(zone);
        }

        if (appointment.Status != AppointmentStatus.Confirmed)
        {
            return Errors.InvalidStatusTransition($"An appointment in status {appointment.Status} cannot be cancelled.");
        }

        if (now >= appointment.StartUtc)
        {
            return Errors.InvalidStatusTransition("An appointment that has already started cannot be cancelled.");
        }

        ApplyRowVersion(appointment, request.RowVersion);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        appointment.CancelByOwner(now, reason);

        var staffName = appointment.Staff?.Name ?? string.Empty;
        var message = notifications.BuildEmail(
            EmailKind.CancellationByOwner, appointment, business, staffName, manageTokens.Create(appointment.Id), reason);
        if (message is not null)
        {
            outbox.Add(message);
        }

        if (!await TrySaveAsync(cancellationToken))
        {
            return await ResolveConflictAsync(business, id, AppointmentStatus.CancelledByOwner, cancellationToken);
        }

        await notifications.AfterCancelledAsync(
            business, appointment, message is null ? [] : [message.Id], cancellationToken);
        return appointment.ToOwnerDto(zone);
    }

    public Task<Result<OwnerAppointmentDto>> CompleteAsync(
        Guid id, AppointmentActionRequest? request, CancellationToken cancellationToken) =>
        FinishAsync(id, request, AppointmentStatus.Completed, cancellationToken);

    public Task<Result<OwnerAppointmentDto>> MarkNoShowAsync(
        Guid id, AppointmentActionRequest? request, CancellationToken cancellationToken) =>
        FinishAsync(id, request, AppointmentStatus.NoShow, cancellationToken);

    private async Task<Result<OwnerAppointmentDto>> FinishAsync(
        Guid id, AppointmentActionRequest? request, AppointmentStatus target, CancellationToken cancellationToken)
    {
        request ??= new AppointmentActionRequest(null);
        var loaded = await LoadAsync(id, cancellationToken);
        if (loaded.Error is not null)
        {
            return loaded.Error;
        }

        if (ActionValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var (appointment, business) = (loaded.Appointment!, loaded.Business!);
        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var now = clock.UtcNowSeconds();

        if (appointment.Status == target)
        {
            return appointment.ToOwnerDto(zone);
        }

        if (appointment.Status != AppointmentStatus.Confirmed)
        {
            return Errors.InvalidStatusTransition($"An appointment in status {appointment.Status} cannot become {target}.");
        }

        if (now < appointment.StartUtc)
        {
            return Errors.InvalidStatusTransition("An appointment can only be completed or marked as no-show after it starts.");
        }

        ApplyRowVersion(appointment, request.RowVersion);
        if (target == AppointmentStatus.Completed)
        {
            appointment.Complete(now);
        }
        else
        {
            appointment.MarkNoShow(now);
        }

        if (!await TrySaveAsync(cancellationToken))
        {
            return await ResolveConflictAsync(business, id, target, cancellationToken);
        }

        await notifications.AfterUpdatedAsync(business, appointment, cancellationToken);
        return appointment.ToOwnerDto(zone);
    }

    private async Task<(Appointment? Appointment, Business? Business, Error? Error)> LoadAsync(
        Guid id, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return (null, null, business.Error);
        }

        var appointment = await appointments.GetAsync(business.Value.Id, id, cancellationToken);
        return appointment is null
            ? (null, null, Errors.NotFound("appointment"))
            : (appointment, business.Value, null);
    }

    private void ApplyRowVersion(Appointment appointment, string? rowVersion)
    {
        if (!string.IsNullOrEmpty(rowVersion))
        {
            appointments.SetExpectedRowVersion(appointment, Convert.FromBase64String(rowVersion));
        }
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (ConcurrencyConflictException)
        {
            unitOfWork.DiscardChanges();
            return false;
        }
    }

    /// <summary>A double click is not a conflict: when the parallel request did the same thing, return its result.</summary>
    private async Task<Result<OwnerAppointmentDto>> ResolveConflictAsync(
        Business business, Guid id, AppointmentStatus target, CancellationToken cancellationToken)
    {
        var current = await appointments.GetAsync(business.Id, id, cancellationToken);
        return current?.Status == target
            ? current.ToOwnerDto(BusinessTime.GetZone(business.TimeZoneId))
            : Errors.ConcurrencyConflict();
    }
}
