using Mawid.Domain;

namespace Mawid.Application.Dtos;

public sealed record BusinessDto(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    string? Phone,
    string? Address,
    string TimeZoneId,
    int MinNoticeMinutes,
    int MaxAdvanceDays,
    int CancellationCutoffMinutes,
    bool IsActive,
    DateTime CreatedAtUtc);

public sealed record CreateBusinessRequest(
    string? Name,
    string? Slug,
    string? Phone,
    string? Address,
    string? Description,
    string? TimeZoneId);

/// <summary>Slug and time zone are immutable and therefore not accepted.</summary>
public sealed record UpdateBusinessRequest(
    string? Name,
    string? Description,
    string? Phone,
    string? Address,
    int? MinNoticeMinutes,
    int? MaxAdvanceDays,
    int? CancellationCutoffMinutes,
    bool? IsActive);

public sealed record ServiceDto(
    Guid Id,
    string Name,
    string? Description,
    int DurationMinutes,
    decimal Price,
    bool IsActive,
    int SortOrder);

public sealed record UpsertServiceRequest(
    string? Name,
    string? Description,
    int? DurationMinutes,
    decimal? Price,
    int? SortOrder,
    bool? IsActive);

public sealed record StaffDto(
    Guid Id,
    string Name,
    string? Phone,
    bool IsActive,
    int SortOrder,
    IReadOnlyList<Guid> ServiceIds);

public sealed record UpsertStaffRequest(string? Name, string? Phone, int? SortOrder, bool? IsActive);

public sealed record SetStaffServicesRequest(IReadOnlyList<Guid>? ServiceIds);

/// <param name="DayOfWeek">0 = Sunday … 6 = Saturday.</param>
/// <param name="Start"><c>HH:mm</c>.</param>
/// <param name="End"><c>HH:mm</c>.</param>
public sealed record WorkingIntervalDto(int DayOfWeek, string? Start, string? End);

/// <summary>Input form: the day is required (a missing value must not silently become Sunday).</summary>
public sealed record WorkingIntervalRequest(int? DayOfWeek, string? Start, string? End);

public sealed record ReplaceWorkingHoursRequest(IReadOnlyList<WorkingIntervalRequest>? Intervals);

public sealed record WorkingHoursDto(IReadOnlyList<WorkingIntervalDto> Intervals);

public sealed record TimeOffDto(Guid Id, DateOnly StartDate, DateOnly EndDate, string? Reason);

public sealed record CreateTimeOffRequest(DateOnly? StartDate, DateOnly? EndDate, string? Reason);

public sealed record TimeOffCreatedDto(TimeOffDto TimeOff, IReadOnlyList<Guid> ConflictingAppointmentIds);

public sealed record AppointmentServiceRefDto(Guid Id, string Name, int DurationMinutes);

public sealed record OwnerAppointmentDto(
    Guid Id,
    AppointmentStatus Status,
    DateTime StartUtc,
    DateTime EndUtc,
    DateOnly LocalDate,
    string LocalStartTime,
    AppointmentServiceRefDto Service,
    PersonRefDto Staff,
    CustomerDto Customer,
    decimal? Price,
    AppointmentSource Source,
    string? Notes,
    string? CancellationReason,
    string RowVersion);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record OwnerAppointmentListQuery(
    DateOnly? From,
    DateOnly? To,
    Guid? StaffId,
    AppointmentStatus? Status,
    int? Page,
    int? PageSize);

/// <param name="RowVersion">Base64 value from the appointment; when sent, a stale value yields <c>concurrency_conflict</c>.</param>
public sealed record CancelAppointmentRequest(string? Reason, string? RowVersion);

public sealed record AppointmentActionRequest(string? RowVersion);

public sealed record DashboardTotalsDto(int Confirmed, int Completed, int Cancelled, int NoShow);

public sealed record ServiceCountDto(Guid ServiceId, string Name, int Count);

public sealed record StaffCountDto(Guid StaffId, string Name, int Count);

public sealed record DashboardSummaryDto(
    DateOnly From,
    DateOnly To,
    DashboardTotalsDto Totals,
    decimal RevenueCompleted,
    int UpcomingToday,
    int Next7Days,
    IReadOnlyList<ServiceCountDto> ByService,
    IReadOnlyList<StaffCountDto> ByStaff);
