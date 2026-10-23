using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public sealed record AppointmentQuery(
    Guid BusinessId,
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    Guid? StaffId,
    AppointmentStatus? Status,
    int Page,
    int PageSize);

public sealed record NameCount(Guid Id, string Name, int Count);

public sealed record DashboardStats(
    int Confirmed,
    int Completed,
    int Cancelled,
    int NoShow,
    decimal RevenueCompleted,
    int UpcomingToday,
    int Next7Days,
    IReadOnlyList<NameCount> ByService,
    IReadOnlyList<NameCount> ByStaff);

public interface IAppointmentRepository
{
    void Add(Appointment appointment);

    /// <summary>Tracked, with Slots and Staff loaded. Null when the appointment belongs to another business.</summary>
    Task<Appointment?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken);

    /// <summary>Tracked, with Slots and Staff loaded. No tenant filter: the guest manage token authorises access.</summary>
    Task<Appointment?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Appointment?> GetByIdempotencyKeyAsync(
        Guid businessId, string idempotencyKey, CancellationToken cancellationToken);

    Task<int> CountUpcomingConfirmedForPhoneAsync(
        Guid businessId, string phone, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Occupied 15-minute cells of the given staff with start in [fromUtc, toUtcExclusive).</summary>
    Task<IReadOnlyList<AppointmentSlot>> GetSlotsAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken);

    /// <summary>Non-cancelled appointments per staff with start in [fromUtc, toUtcExclusive).</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountActiveByStaffAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken);

    /// <summary>Read-only page with Staff loaded, ordered by StartUtc.</summary>
    Task<(IReadOnlyList<Appointment> Items, int TotalCount)> ListAsync(
        AppointmentQuery query, CancellationToken cancellationToken);

    Task<bool> HasUpcomingConfirmedForServiceAsync(
        Guid serviceId, DateTime nowUtc, CancellationToken cancellationToken);

    Task<bool> HasUpcomingConfirmedForStaffAsync(
        Guid staffId, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Upcoming Confirmed appointments of the staff member starting in [fromUtc, toUtcExclusive).</summary>
    Task<IReadOnlyList<Guid>> GetUpcomingConfirmedIdsAsync(
        Guid staffId, DateTime fromUtc, DateTime toUtcExclusive, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Tracked reminder candidates (rules in docs/spec/03), oldest start first.</summary>
    Task<IReadOnlyList<Appointment>> GetReminderCandidatesAsync(
        DateTime nowUtc, int batchSize, CancellationToken cancellationToken);

    Task<DashboardStats> GetDashboardStatsAsync(
        Guid businessId,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        DateTime nowUtc,
        DateTime endOfTodayUtc,
        CancellationToken cancellationToken);

    /// <summary>Makes the next save fail with <see cref="ConcurrencyConflictException"/> if the row changed.</summary>
    void SetExpectedRowVersion(Appointment appointment, byte[] rowVersion);
}
