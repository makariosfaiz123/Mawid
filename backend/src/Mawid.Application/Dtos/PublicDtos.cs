using Mawid.Domain;

namespace Mawid.Application.Dtos;

public sealed record BookingRulesDto(int MinNoticeMinutes, int MaxAdvanceDays, int CancellationCutoffMinutes);

public sealed record PublicServiceDto(Guid Id, string Name, string? Description, int DurationMinutes, decimal Price);

public sealed record PublicStaffDto(Guid Id, string Name, IReadOnlyList<Guid> ServiceIds);

public sealed record PublicBusinessDto(
    string Slug,
    string Name,
    string? Description,
    string? Phone,
    string? Address,
    string TimeZoneId,
    bool IsAcceptingBookings,
    BookingRulesDto BookingRules,
    IReadOnlyList<PublicServiceDto> Services,
    IReadOnlyList<PublicStaffDto> Staff);

public sealed record AvailableDayDto(DateOnly Date, int SlotCount);

public sealed record AvailabilityDaysDto(IReadOnlyList<AvailableDayDto> Days);

/// <param name="LocalTime">Business-local <c>HH:mm</c>.</param>
public sealed record SlotDto(DateTime StartUtc, string LocalTime);

public sealed record AvailabilitySlotsDto(DateOnly Date, string TimeZoneId, IReadOnlyList<SlotDto> Slots);

public sealed record CustomerRequest(string? Name, string? Phone, string? Email);

public sealed record CreateAppointmentRequest(
    Guid ServiceId,
    Guid? StaffId,
    DateTime StartUtc,
    CustomerRequest? Customer,
    string? Language,
    string? Notes);

public sealed record BookingServiceDto(Guid Id, string Name, int DurationMinutes, decimal Price);

public sealed record PersonRefDto(Guid Id, string Name);

public sealed record CustomerDto(string Name, string Phone, string? Email);

public sealed record BookingResponse(
    Guid Id,
    AppointmentStatus Status,
    DateTime StartUtc,
    DateTime EndUtc,
    BookingServiceDto Service,
    PersonRefDto Staff,
    CustomerDto Customer,
    string ManageToken,
    DateTime CancelUntilUtc);

public sealed record BookingOutcome(BookingResponse Appointment, bool Replayed);

public sealed record BusinessContactDto(string Slug, string Name, string? Phone, string? Address, string TimeZoneId);

public sealed record PublicAppointmentDto(
    Guid Id,
    AppointmentStatus Status,
    DateTime StartUtc,
    DateTime EndUtc,
    DateOnly LocalDate,
    string LocalStartTime,
    BookingServiceDto Service,
    PersonRefDto Staff,
    CustomerDto Customer,
    bool CanCancel,
    DateTime CancelUntilUtc,
    BusinessContactDto Business);
