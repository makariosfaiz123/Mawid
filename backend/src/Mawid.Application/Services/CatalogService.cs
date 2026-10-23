using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;

namespace Mawid.Application.Services;

public interface ICatalogService
{
    Task<Result<IReadOnlyList<ServiceDto>>> ListAsync(CancellationToken cancellationToken);

    Task<Result<ServiceDto>> CreateAsync(UpsertServiceRequest request, CancellationToken cancellationToken);

    Task<Result<ServiceDto>> UpdateAsync(Guid id, UpsertServiceRequest request, CancellationToken cancellationToken);

    /// <summary>Archives (IsActive = false); the service is never hard-deleted.</summary>
    Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class CatalogService(
    IServiceRepository services,
    IAppointmentRepository appointments,
    IUnitOfWork unitOfWork,
    ICurrentBusinessAccessor currentBusiness,
    TimeProvider clock) : ICatalogService
{
    private static readonly UpsertServiceRequestValidator Validator = new();

    public async Task<Result<IReadOnlyList<ServiceDto>>> ListAsync(CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        var items = await services.ListAsync(business.Value.Id, includeInactive: true, cancellationToken);
        return items.Select(s => s.ToDto()).ToList();
    }

    public async Task<Result<ServiceDto>> CreateAsync(UpsertServiceRequest request, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        if (Validator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var sortOrder = request.SortOrder ?? await services.NextSortOrderAsync(business.Value.Id, cancellationToken);
        var service = Service.Create(
            business.Value.Id,
            request.Name!.Trim(),
            Normalize(request.Description),
            request.DurationMinutes!.Value,
            request.Price!.Value,
            sortOrder,
            clock.UtcNowSeconds());
        if (request.IsActive == false)
        {
            service.Archive();
        }

        services.Add(service);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return service.ToDto();
    }

    public async Task<Result<ServiceDto>> UpdateAsync(
        Guid id, UpsertServiceRequest request, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        var service = await services.GetAsync(business.Value.Id, id, cancellationToken);
        if (service is null)
        {
            return Errors.NotFound("service");
        }

        if (Validator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var isActive = request.IsActive ?? service.IsActive;
        if (service.IsActive && !isActive
            && await appointments.HasUpcomingConfirmedForServiceAsync(service.Id, clock.UtcNowSeconds(), cancellationToken))
        {
            return Errors.HasUpcomingAppointments();
        }

        service.Update(
            request.Name!.Trim(),
            Normalize(request.Description),
            request.DurationMinutes!.Value,
            request.Price!.Value,
            request.SortOrder,
            isActive);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return service.ToDto();
    }

    public async Task<Result> ArchiveAsync(Guid id, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        var service = await services.GetAsync(business.Value.Id, id, cancellationToken);
        if (service is null)
        {
            return Errors.NotFound("service");
        }

        if (!service.IsActive)
        {
            return Result.Success();
        }

        if (await appointments.HasUpcomingConfirmedForServiceAsync(service.Id, clock.UtcNowSeconds(), cancellationToken))
        {
            return Errors.HasUpcomingAppointments();
        }

        service.Archive();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
