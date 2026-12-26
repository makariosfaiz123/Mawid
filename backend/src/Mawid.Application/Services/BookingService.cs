using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;
using Mawid.Domain.ValueObjects;
using NodaTime;

namespace Mawid.Application.Services;

public interface IBookingService
{
    /// <summary>Guest booking through the public page.</summary>
    Task<Result<BookingOutcome>> CreatePublicAsync(
        string slug, CreateAppointmentRequest request, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Owner booking (phone / walk-in) for the signed-in owner's business.</summary>
    Task<Result<BookingOutcome>> CreateManualAsync(
        CreateAppointmentRequest request, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Booking for an already-resolved business (used by seeding). Behaves like the owner flow.</summary>
    Task<Result<BookingOutcome>> CreateForBusinessAsync(
        Business business,
        CreateAppointmentRequest request,
        AppointmentSource source,
        string? idempotencyKey,
        CancellationToken cancellationToken);

    Task<Result<PublicAppointmentDto>> GetPublicAsync(Guid id, string? manageToken, CancellationToken cancellationToken);

    Task<Result<PublicAppointmentDto>> CancelPublicAsync(Guid id, string? manageToken, CancellationToken cancellationToken);
}

public sealed class BookingService(
    IBusinessRepository businesses,
    IServiceRepository services,
    IStaffRepository staffRepository,
    IAppointmentRepository appointments,
    IOutboxRepository outbox,
    IUnitOfWork unitOfWork,
    AvailabilityEngine engine,
    IManageTokenService manageTokens,
    ICurrentBusinessAccessor currentBusiness,
    AppointmentNotifications notifications,
    TimeProvider clock) : IBookingService
{
    public const int MaxUpcomingBookingsPerPhone = 3;
    public const int MaxIdempotencyKeyLength = 64;

    private static readonly CreateAppointmentRequestValidator OnlineValidator = new(emailRequired: true);
    private static readonly CreateAppointmentRequestValidator ManualValidator = new(emailRequired: false);

    public async Task<Result<BookingOutcome>> CreatePublicAsync(
        string slug, CreateAppointmentRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (Validate(OnlineValidator, request, idempotencyKey) is { } invalid)
        {
            return invalid;
        }

        var business = SlugRules.IsValidFormat(slug)
            ? await businesses.GetBySlugAsync(slug, cancellationToken)
            : null;
        if (business is null)
        {
            return Errors.NotFound("business");
        }

        return await CreateCoreAsync(business, request, AppointmentSource.Online, idempotencyKey, cancellationToken);
    }

    public async Task<Result<BookingOutcome>> CreateManualAsync(
        CreateAppointmentRequest request, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var business = await currentBusiness.GetBusinessAsync(cancellationToken);
        if (business.IsFailure)
        {
            return business.Error!;
        }

        return await CreateForBusinessAsync(
            business.Value, request, AppointmentSource.Manual, idempotencyKey, cancellationToken);
    }

    public async Task<Result<BookingOutcome>> CreateForBusinessAsync(
        Business business,
        CreateAppointmentRequest request,
        AppointmentSource source,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var validator = source == AppointmentSource.Online ? OnlineValidator : ManualValidator;
        if (Validate(validator, request, idempotencyKey) is { } invalid)
        {
            return invalid;
        }

        return await CreateCoreAsync(business, request, source, idempotencyKey, cancellationToken);
    }

    public async Task<Result<PublicAppointmentDto>> GetPublicAsync(
        Guid id, string? manageToken, CancellationToken cancellationToken)
    {
        // The token is verified before any lookup so a wrong token reveals nothing about existence.
        if (!manageTokens.Verify(id, manageToken))
        {
            return Errors.InvalidManageToken();
        }

        var appointment = await appointments.GetByIdAsync(id, cancellationToken);
        if (appointment is null)
        {
            return Errors.NotFound("appointment");
        }

        var business = await businesses.GetByIdAsync(appointment.BusinessId, cancellationToken);
        return business is null
            ? Errors.NotFound("appointment")
            : appointment.ToPublicDto(business, appointment.Staff?.Name ?? string.Empty, clock.UtcNowSeconds());
    }

    public async Task<Result<PublicAppointmentDto>> CancelPublicAsync(
        Guid id, string? manageToken, CancellationToken cancellationToken)
    {
        if (!manageTokens.Verify(id, manageToken))
        {
            return Errors.InvalidManageToken();
        }

        var appointment = await appointments.GetByIdAsync(id, cancellationToken);
        if (appointment is null)
        {
            return Errors.NotFound("appointment");
        }

        var business = await businesses.GetByIdAsync(appointment.BusinessId, cancellationToken);
        if (business is null)
        {
            return Errors.NotFound("appointment");
        }

        var now = clock.UtcNowSeconds();
        var staffName = appointment.Staff?.Name ?? string.Empty;

        // Cancelling twice as the same actor is idempotent.
        if (appointment.Status == AppointmentStatus.CancelledByCustomer)
        {
            return appointment.ToPublicDto(business, staffName, now);
        }

        if (appointment.Status != AppointmentStatus.Confirmed)
        {
            return Errors.InvalidStatusTransition($"An appointment in status {appointment.Status} cannot be cancelled.");
        }

        if (!appointment.CanBeCancelledByCustomer(now, business.CancellationCutoffMinutes))
        {
            return Errors.CancellationWindowClosed();
        }

        appointment.CancelByCustomer(now);
        var message = notifications.BuildEmail(
            EmailKind.CancellationByCustomer, appointment, business, staffName, manageToken);
        if (message is not null)
        {
            outbox.Add(message);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // A double click is not a conflict: when the parallel request also cancelled, the goal is met.
            unitOfWork.DiscardChanges();
            var current = await appointments.GetByIdAsync(id, cancellationToken);
            return current?.Status == AppointmentStatus.CancelledByCustomer
                ? current.ToPublicDto(business, staffName, now)
                : Errors.ConcurrencyConflict();
        }

        await notifications.AfterCancelledAsync(
            business, appointment, message is null ? [] : [message.Id], cancellationToken);
        return appointment.ToPublicDto(business, staffName, now);
    }

    private static Error? Validate(
        CreateAppointmentRequestValidator validator, CreateAppointmentRequest request, string? idempotencyKey)
    {
        if (idempotencyKey is { Length: > MaxIdempotencyKeyLength })
        {
            return Errors.Validation("Idempotency-Key", $"The key must be at most {MaxIdempotencyKeyLength} characters.");
        }

        return validator.Check(request);
    }

    private async Task<Result<BookingOutcome>> CreateCoreAsync(
        Business business,
        CreateAppointmentRequest request,
        AppointmentSource source,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var isOnline = source == AppointmentSource.Online;
        var startUtc = NormalizeUtc(request.StartUtc);
        PhoneNumber.TryParse(request.Customer!.Phone, out var phone);
        var language = request.Language ?? "ar";
        var now = clock.UtcNowSeconds();
        var zone = BusinessTime.GetZone(business.TimeZoneId);

        // 3. Idempotency runs before any time-based rule so that a late retry still replays.
        var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey;
        if (key is not null && await FindReplayAsync(business, key, request, startUtc, phone!, cancellationToken) is { } replay)
        {
            return replay;
        }

        // 4. Business accepts bookings.
        if (!business.IsActive)
        {
            return Errors.BusinessInactive();
        }

        // 5. Service.
        var service = await services.GetAsync(business.Id, request.ServiceId, cancellationToken);
        if (service is null || !service.IsActive)
        {
            return Errors.NotFound("service");
        }

        // 6. Requested staff member.
        Staff? requested = null;
        if (request.StaffId is { } staffId)
        {
            requested = await staffRepository.GetAsync(business.Id, staffId, cancellationToken);
            if (requested is null || !requested.IsActive)
            {
                return Errors.NotFound("staff member");
            }

            if (!requested.Offers(service.Id))
            {
                return Errors.StaffNotOfferingService();
            }
        }

        if (isOnline)
        {
            // 7. Booking window.
            var localDate = BusinessTime.LocalDateOf(startUtc, zone);
            var today = BusinessTime.Today(now, zone);
            if (startUtc < now.AddMinutes(business.MinNoticeMinutes)
                || localDate > today.AddDays(business.MaxAdvanceDays))
            {
                return Errors.OutsideBookingWindow();
            }

            // 8. Customer limit.
            var upcoming = await appointments.CountUpcomingConfirmedForPhoneAsync(
                business.Id, phone!, now, cancellationToken);
            if (upcoming >= MaxUpcomingBookingsPerPhone)
            {
                return Errors.TooManyUpcomingBookings();
            }
        }

        // 9–10. Resolve the staff member(s) for whom the start time is a valid candidate.
        var candidates = await ResolveCandidatesAsync(
            business, service, requested, startUtc, zone, bypassWindow: !isOnline, cancellationToken);
        if (candidates.Count == 0)
        {
            return await SlotTakenOrReplayAsync(business, key, request, startUtc, phone!, cancellationToken);
        }

        // 11–12. Persist appointment + slots + outbox in one SaveChanges; fall through the candidates on slot collisions.
        var customer = new CustomerInfo(request.Customer.Name!.Trim(), phone!, NormalizeEmail(request.Customer.Email));
        var notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        foreach (var staff in candidates)
        {
            var appointment = Appointment.Create(
                business.Id, staff.Id, service, startUtc, customer, language, notes, source, key, now);
            var manageToken = manageTokens.Create(appointment.Id);
            var message = notifications.BuildEmail(
                EmailKind.BookingConfirmation, appointment, business, staff.Name, manageToken);

            appointments.Add(appointment);
            if (message is not null)
            {
                outbox.Add(message);
            }

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (UniqueConstraintViolationException ex)
            {
                unitOfWork.DiscardChanges();

                if (ex.ConstraintName == ConstraintNames.AppointmentIdempotencyKey && key is not null)
                {
                    // A parallel request with the same key won the race: replay its result.
                    return await SlotTakenOrReplayAsync(business, key, request, startUtc, phone!, cancellationToken);
                }

                if (ex.ConstraintName == ConstraintNames.AppointmentSlotsPrimaryKey)
                {
                    continue;
                }

                throw;
            }

            // 13. Best-effort side effects after commit.
            await notifications.AfterCreatedAsync(
                business, appointment, message is null ? [] : [message.Id], cancellationToken);
            return new BookingOutcome(appointment.ToBookingResponse(business, staff.Name, manageToken), Replayed: false);
        }

        return await SlotTakenOrReplayAsync(business, key, request, startUtc, phone!, cancellationToken);
    }

    /// <summary>
    /// Staff members for whom <paramref name="startUtc"/> is a valid candidate, in preference order.
    /// "Any available" → least-loaded for that local day, ties by SortOrder then Name.
    /// </summary>
    private async Task<IReadOnlyList<Staff>> ResolveCandidatesAsync(
        Business business,
        Service service,
        Staff? requested,
        DateTime startUtc,
        DateTimeZone zone,
        bool bypassWindow,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Staff> eligible = requested is not null
            ? [requested]
            : await staffRepository.ListEligibleAsync(business.Id, service.Id, null, cancellationToken);
        if (eligible.Count == 0)
        {
            return [];
        }

        var date = BusinessTime.LocalDateOf(startUtc, zone);
        var start = BusinessTime.ToInstant(startUtc);
        var availability = await engine.ComputeAsync(
            business, service.DurationMinutes, eligible, date, date, bypassWindow, cancellationToken);

        var validIds = availability.Where(a => a.Starts.Contains(start)).Select(a => a.StaffId).ToHashSet();
        var valid = eligible.Where(s => validIds.Contains(s.Id)).ToList();
        if (valid.Count <= 1 || requested is not null)
        {
            return valid;
        }

        var load = await appointments.CountActiveByStaffAsync(
            valid.Select(s => s.Id).ToList(),
            BusinessTime.StartOfDayUtc(date, zone),
            BusinessTime.EndOfDayUtc(date, zone),
            cancellationToken);

        return valid
            .OrderBy(s => load.GetValueOrDefault(s.Id))
            .ThenBy(s => s.SortOrder)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<Result<BookingOutcome>> SlotTakenOrReplayAsync(
        Business business,
        string? key,
        CreateAppointmentRequest request,
        DateTime startUtc,
        string phone,
        CancellationToken cancellationToken)
    {
        // A twin request with the same Idempotency-Key may have just taken the slot: that is a replay, not a conflict.
        if (key is not null && await FindReplayAsync(business, key, request, startUtc, phone, cancellationToken) is { } replay)
        {
            return replay;
        }

        return Errors.SlotTaken();
    }

    private async Task<Result<BookingOutcome>?> FindReplayAsync(
        Business business,
        string key,
        CreateAppointmentRequest request,
        DateTime startUtc,
        string phone,
        CancellationToken cancellationToken)
    {
        var existing = await appointments.GetByIdempotencyKeyAsync(business.Id, key, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        var samePayload = existing.ServiceId == request.ServiceId
                          && existing.StartUtc == startUtc
                          && existing.CustomerPhone == phone
                          && (request.StaffId is null || existing.StaffId == request.StaffId);
        if (!samePayload)
        {
            return Errors.IdempotencyKeyReuse();
        }

        var staffName = existing.Staff?.Name ?? (await staffRepository.GetAsync(business.Id, existing.StaffId, cancellationToken))?.Name ?? string.Empty;
        return new BookingOutcome(
            existing.ToBookingResponse(business, staffName, manageTokens.Create(existing.Id)),
            Replayed: true);
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static string? NormalizeEmail(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim();
}
