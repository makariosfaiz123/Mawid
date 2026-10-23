using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.ValueObjects;

namespace Mawid.Application.Services;

public interface IBusinessService
{
    Task<Result<PublicBusinessDto>> GetPublicAsync(string slug, CancellationToken cancellationToken);

    Task<Result<BusinessDto>> CreateAsync(CreateBusinessRequest request, CancellationToken cancellationToken);

    Task<Result<BusinessDto>> GetOwnAsync(CancellationToken cancellationToken);

    Task<Result<BusinessDto>> UpdateAsync(UpdateBusinessRequest request, CancellationToken cancellationToken);
}

public sealed class BusinessService(
    IBusinessRepository businesses,
    IServiceRepository services,
    IStaffRepository staffRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ICurrentBusinessAccessor currentBusiness,
    TimeProvider clock) : IBusinessService
{
    private static readonly CreateBusinessRequestValidator CreateValidator = new();
    private static readonly UpdateBusinessRequestValidator UpdateValidator = new();

    public async Task<Result<PublicBusinessDto>> GetPublicAsync(string slug, CancellationToken cancellationToken)
    {
        // Malformed slugs cannot exist; answer without touching the database.
        if (!SlugRules.IsValidFormat(slug))
        {
            return Errors.NotFound("business");
        }

        var business = await businesses.GetBySlugAsync(slug, cancellationToken);
        if (business is null)
        {
            return Errors.NotFound("business");
        }

        var activeServices = await services.ListAsync(business.Id, includeInactive: false, cancellationToken);
        var activeServiceIds = activeServices.Select(s => s.Id).ToHashSet();
        var activeStaff = await staffRepository.ListAsync(business.Id, includeInactive: false, cancellationToken);

        return new PublicBusinessDto(
            business.Slug,
            business.Name,
            business.Description,
            business.Phone,
            business.Address,
            business.TimeZoneId,
            business.IsActive,
            business.ToRulesDto(),
            activeServices.Select(s => s.ToPublicDto()).ToList(),
            activeStaff
                .Select(s => new PublicStaffDto(s.Id, s.Name, s.ServiceIds.Where(activeServiceIds.Contains).ToList()))
                .ToList());
    }

    public async Task<Result<BusinessDto>> CreateAsync(CreateBusinessRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Errors.Unauthorized();
        }

        if (CreateValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        if (await businesses.GetByOwnerAsync(userId, cancellationToken) is not null)
        {
            return Errors.BusinessAlreadyExists();
        }

        var slug = request.Slug!;
        if (await businesses.SlugExistsAsync(slug, cancellationToken))
        {
            return Errors.SlugTaken();
        }

        var business = Business.Create(
            userId,
            request.Name!.Trim(),
            slug,
            Normalize(request.Description),
            Normalize(request.Phone),
            Normalize(request.Address),
            string.IsNullOrWhiteSpace(request.TimeZoneId) ? Business.DefaultTimeZoneId : request.TimeZoneId,
            clock.UtcNowSeconds());
        businesses.Add(business);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName == ConstraintNames.BusinessSlug)
        {
            return Errors.SlugTaken();
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName == ConstraintNames.BusinessOwner)
        {
            return Errors.BusinessAlreadyExists();
        }

        return business.ToDto();
    }

    public async Task<Result<BusinessDto>> GetOwnAsync(CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        return business.IsFailure ? business.Error! : business.Value.ToDto();
    }

    public async Task<Result<BusinessDto>> UpdateAsync(UpdateBusinessRequest request, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        if (UpdateValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        business.Value.Update(
            request.Name!.Trim(),
            Normalize(request.Description),
            Normalize(request.Phone),
            Normalize(request.Address),
            request.MinNoticeMinutes!.Value,
            request.MaxAdvanceDays!.Value,
            request.CancellationCutoffMinutes!.Value,
            request.IsActive!.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return business.Value.ToDto();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
