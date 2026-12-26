using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public interface IStaffRepository
{
    /// <summary>Tracked, with <see cref="Staff.ServiceLinks"/> loaded. Null when not in the business.</summary>
    Task<Staff?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken);

    /// <summary>Read-only, with <see cref="Staff.ServiceLinks"/> loaded, ordered by SortOrder then Name.</summary>
    Task<IReadOnlyList<Staff>> ListAsync(Guid businessId, bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Active staff offering the service (or just <paramref name="staffId"/> when given and offering it).</summary>
    Task<IReadOnlyList<Staff>> ListEligibleAsync(
        Guid businessId, Guid serviceId, Guid? staffId, CancellationToken cancellationToken);

    Task<int> NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WorkingHour>> GetWorkingHoursAsync(
        IReadOnlyCollection<Guid> staffIds, CancellationToken cancellationToken);

    /// <summary>For a new staff member (tracked, not yet saved).</summary>
    void AddWorkingHours(IReadOnlyCollection<WorkingHour> hours);

    /// <summary>Replaces every working interval of the staff member in one transaction, saved immediately.</summary>
    Task ReplaceWorkingHoursAsync(
        Guid staffId, IReadOnlyCollection<WorkingHour> hours, CancellationToken cancellationToken);

    /// <summary>Time-off ranges overlapping [from, to] (inclusive local dates).</summary>
    Task<IReadOnlyList<TimeOff>> GetTimeOffsAsync(
        IReadOnlyCollection<Guid> staffIds, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<TimeOff>> ListTimeOffAsync(Guid staffId, CancellationToken cancellationToken);

    /// <summary>Tracked. Null when the time-off belongs to a staff member of another business.</summary>
    Task<TimeOff?> GetTimeOffAsync(Guid businessId, Guid timeOffId, CancellationToken cancellationToken);

    void Add(Staff staff);

    void AddTimeOff(TimeOff timeOff);

    void RemoveTimeOff(TimeOff timeOff);
}
