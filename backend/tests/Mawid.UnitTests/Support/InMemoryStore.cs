using System.Reflection;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;

namespace Mawid.UnitTests.Support;

/// <summary>
/// In-memory implementation of every repository plus <see cref="IUnitOfWork"/>. Adds are buffered until
/// <see cref="SaveChangesAsync"/>, which enforces the same unique constraints the database does
/// (slot primary key, idempotency index, business slug and owner) so services can be tested with fakes.
/// </summary>
public sealed class InMemoryStore :
    IBusinessRepository, IServiceRepository, IStaffRepository, IAppointmentRepository,
    IOutboxRepository, IRefreshTokenRepository, IUnitOfWork
{
    private readonly List<Business> _newBusinesses = [];
    private readonly List<Service> _newServices = [];
    private readonly List<Staff> _newStaff = [];
    private readonly List<Appointment> _newAppointments = [];
    private readonly List<EmailOutboxMessage> _newOutbox = [];
    private readonly List<TimeOff> _newTimeOffs = [];
    private readonly List<TimeOff> _removedTimeOffs = [];
    private readonly List<WorkingHour> _newHours = [];
    private readonly List<Guid> _staffWithReplacedHours = [];
    private readonly List<RefreshToken> _newTokens = [];

    public List<Business> Businesses { get; } = [];
    public List<Service> Services { get; } = [];
    public List<Staff> StaffMembers { get; } = [];
    public List<WorkingHour> WorkingHours { get; } = [];
    public List<TimeOff> TimeOffs { get; } = [];
    public List<Appointment> Appointments { get; } = [];
    public List<EmailOutboxMessage> Outbox { get; } = [];
    public List<RefreshToken> RefreshTokens { get; } = [];

    /// <summary>Runs right before a save is validated; lets a test simulate a concurrent writer.</summary>
    public Action? BeforeSave { get; set; }

    public int SaveCount { get; private set; }

    // ----- IUnitOfWork -----

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        BeforeSave?.Invoke();
        SaveCount++;

        var takenSlots = Appointments.SelectMany(a => a.Slots).Select(s => (s.StaffId, s.SlotStartUtc)).ToHashSet();
        foreach (var slot in _newAppointments.SelectMany(a => a.Slots))
        {
            if (!takenSlots.Add((slot.StaffId, slot.SlotStartUtc)))
            {
                Reject(ConstraintNames.AppointmentSlotsPrimaryKey);
            }
        }

        var keys = Appointments.Where(a => a.IdempotencyKey is not null)
            .Select(a => (a.BusinessId, a.IdempotencyKey)).ToHashSet();
        foreach (var appointment in _newAppointments.Where(a => a.IdempotencyKey is not null))
        {
            if (!keys.Add((appointment.BusinessId, appointment.IdempotencyKey)))
            {
                Reject(ConstraintNames.AppointmentIdempotencyKey);
            }
        }

        var slugs = Businesses.Select(b => b.Slug).ToHashSet();
        var owners = Businesses.Select(b => b.OwnerUserId).ToHashSet();
        foreach (var business in _newBusinesses)
        {
            if (!slugs.Add(business.Slug))
            {
                Reject(ConstraintNames.BusinessSlug);
            }

            if (!owners.Add(business.OwnerUserId))
            {
                Reject(ConstraintNames.BusinessOwner);
            }
        }

        var count = _newBusinesses.Count + _newServices.Count + _newStaff.Count + _newAppointments.Count
                    + _newOutbox.Count + _newTimeOffs.Count + _removedTimeOffs.Count + _newHours.Count + _newTokens.Count;

        Businesses.AddRange(_newBusinesses);
        Services.AddRange(_newServices);
        StaffMembers.AddRange(_newStaff);
        foreach (var appointment in _newAppointments)
        {
            typeof(Appointment).GetProperty(nameof(Appointment.Staff), BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(appointment, StaffMembers.FirstOrDefault(s => s.Id == appointment.StaffId));
        }

        Appointments.AddRange(_newAppointments);
        Outbox.AddRange(_newOutbox);
        TimeOffs.AddRange(_newTimeOffs);
        foreach (var removed in _removedTimeOffs)
        {
            TimeOffs.Remove(removed);
        }

        foreach (var staffId in _staffWithReplacedHours)
        {
            WorkingHours.RemoveAll(h => h.StaffId == staffId);
        }

        WorkingHours.AddRange(_newHours);
        RefreshTokens.AddRange(_newTokens);
        ClearPending();
        return Task.FromResult(count);
    }

    public void DiscardChanges() => ClearPending();

    private void ClearPending()
    {
        _newBusinesses.Clear();
        _newServices.Clear();
        _newStaff.Clear();
        _newAppointments.Clear();
        _newOutbox.Clear();
        _newTimeOffs.Clear();
        _removedTimeOffs.Clear();
        _newHours.Clear();
        _staffWithReplacedHours.Clear();
        _newTokens.Clear();
    }

    private void Reject(string constraint)
    {
        ClearPending();
        throw new UniqueConstraintViolationException(constraint, new InvalidOperationException(constraint));
    }

    // ----- IBusinessRepository -----

    public Task<Business?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Businesses.FirstOrDefault(b => b.Id == id));

    public Task<Business?> GetBySlugAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Businesses.FirstOrDefault(b => b.Slug == slug));

    public Task<Business?> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult(Businesses.FirstOrDefault(b => b.OwnerUserId == ownerUserId));

    public Task<IReadOnlyDictionary<Guid, Business>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Business>>(Businesses.Where(b => ids.Contains(b.Id)).ToDictionary(b => b.Id));

    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(Businesses.Any(b => b.Slug == slug));

    public void Add(Business business) => _newBusinesses.Add(business);

    // ----- IServiceRepository -----

    Task<Service?> IServiceRepository.GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Services.FirstOrDefault(s => s.BusinessId == businessId && s.Id == id));

    public Task<IReadOnlyList<Service>> ListAsync(Guid businessId, bool includeInactive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Service>>(Services
            .Where(s => s.BusinessId == businessId && (includeInactive || s.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToList());

    public Task<IReadOnlyList<Service>> GetActiveByIdsAsync(
        Guid businessId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Service>>(Services
            .Where(s => s.BusinessId == businessId && s.IsActive && ids.Contains(s.Id)).ToList());

    Task<int> IServiceRepository.NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken) =>
        Task.FromResult(Services.Where(s => s.BusinessId == businessId).Select(s => s.SortOrder + 1).DefaultIfEmpty(0).Max());

    public void Add(Service service) => _newServices.Add(service);

    // ----- IStaffRepository -----

    Task<Staff?> IStaffRepository.GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(StaffMembers.FirstOrDefault(s => s.BusinessId == businessId && s.Id == id));

    Task<IReadOnlyList<Staff>> IStaffRepository.ListAsync(
        Guid businessId, bool includeInactive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Staff>>(StaffMembers
            .Where(s => s.BusinessId == businessId && (includeInactive || s.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToList());

    public Task<IReadOnlyList<Staff>> ListEligibleAsync(
        Guid businessId, Guid serviceId, Guid? staffId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Staff>>(StaffMembers
            .Where(s => s.BusinessId == businessId && s.IsActive && s.Offers(serviceId) && (staffId is null || s.Id == staffId))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToList());

    Task<int> IStaffRepository.NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken) =>
        Task.FromResult(StaffMembers.Where(s => s.BusinessId == businessId).Select(s => s.SortOrder + 1).DefaultIfEmpty(0).Max());

    public Task<IReadOnlyList<WorkingHour>> GetWorkingHoursAsync(
        IReadOnlyCollection<Guid> staffIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<WorkingHour>>(WorkingHours.Where(h => staffIds.Contains(h.StaffId)).ToList());

    public Task ReplaceWorkingHoursAsync(
        Guid staffId, IReadOnlyCollection<WorkingHour> hours, CancellationToken cancellationToken)
    {
        _staffWithReplacedHours.Add(staffId);
        _newHours.AddRange(hours);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TimeOff>> GetTimeOffsAsync(
        IReadOnlyCollection<Guid> staffIds, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TimeOff>>(TimeOffs
            .Where(t => staffIds.Contains(t.StaffId) && t.StartDate <= to && t.EndDate >= from).ToList());

    public Task<IReadOnlyList<TimeOff>> ListTimeOffAsync(Guid staffId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TimeOff>>(TimeOffs.Where(t => t.StaffId == staffId).ToList());

    public Task<TimeOff?> GetTimeOffAsync(Guid businessId, Guid timeOffId, CancellationToken cancellationToken)
    {
        var timeOff = TimeOffs.FirstOrDefault(t => t.Id == timeOffId);
        var owned = timeOff is not null
                    && StaffMembers.Any(s => s.Id == timeOff.StaffId && s.BusinessId == businessId);
        return Task.FromResult(owned ? timeOff : null);
    }

    public void Add(Staff staff) => _newStaff.Add(staff);

    public void AddTimeOff(TimeOff timeOff) => _newTimeOffs.Add(timeOff);

    public void RemoveTimeOff(TimeOff timeOff) => _removedTimeOffs.Add(timeOff);

    // ----- IAppointmentRepository -----

    public void Add(Appointment appointment) => _newAppointments.Add(appointment);

    Task<Appointment?> IAppointmentRepository.GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.FirstOrDefault(a => a.BusinessId == businessId && a.Id == id));

    Task<Appointment?> IAppointmentRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.FirstOrDefault(a => a.Id == id));

    public Task<Appointment?> GetByIdempotencyKeyAsync(
        Guid businessId, string idempotencyKey, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.FirstOrDefault(a => a.BusinessId == businessId && a.IdempotencyKey == idempotencyKey));

    public Task<int> CountUpcomingConfirmedForPhoneAsync(
        Guid businessId, string phone, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.Count(a => a.BusinessId == businessId && a.CustomerPhone == phone
            && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc));

    public Task<IReadOnlyList<AppointmentSlot>> GetSlotsAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AppointmentSlot>>(Appointments.SelectMany(a => a.Slots)
            .Where(s => staffIds.Contains(s.StaffId) && s.SlotStartUtc >= fromUtc && s.SlotStartUtc < toUtcExclusive).ToList());

    public Task<IReadOnlyDictionary<Guid, int>> CountActiveByStaffAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(Appointments
            .Where(a => staffIds.Contains(a.StaffId) && !a.IsCancelled && a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive)
            .GroupBy(a => a.StaffId).ToDictionary(g => g.Key, g => g.Count()));

    public Task<(IReadOnlyList<Appointment> Items, int TotalCount)> ListAsync(
        AppointmentQuery query, CancellationToken cancellationToken)
    {
        var filtered = Appointments
            .Where(a => a.BusinessId == query.BusinessId && a.StartUtc >= query.FromUtc && a.StartUtc < query.ToUtcExclusive
                        && (query.StaffId is null || a.StaffId == query.StaffId)
                        && (query.Status is null || a.Status == query.Status))
            .OrderBy(a => a.StartUtc).ToList();
        IReadOnlyList<Appointment> page = filtered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return Task.FromResult((page, filtered.Count));
    }

    public Task<bool> HasUpcomingConfirmedForServiceAsync(Guid serviceId, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.Any(a => a.ServiceId == serviceId && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc));

    public Task<bool> HasUpcomingConfirmedForStaffAsync(Guid staffId, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult(Appointments.Any(a => a.StaffId == staffId && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc));

    public Task<IReadOnlyList<Guid>> GetUpcomingConfirmedIdsAsync(
        Guid staffId, DateTime fromUtc, DateTime toUtcExclusive, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>(Appointments
            .Where(a => a.StaffId == staffId && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc
                        && a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive)
            .Select(a => a.Id).ToList());

    public Task<IReadOnlyList<Appointment>> GetReminderCandidatesAsync(
        DateTime nowUtc, int batchSize, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Appointment>>(Appointments
            .Where(a => a.Status == AppointmentStatus.Confirmed && a.ReminderQueuedAtUtc is null
                        && a.StartUtc > nowUtc && a.StartUtc <= nowUtc.AddHours(24)
                        && a.StartUtc - a.CreatedAtUtc > TimeSpan.FromHours(24)
                        && !string.IsNullOrEmpty(a.CustomerEmail))
            .OrderBy(a => a.StartUtc).Take(batchSize).ToList());

    public Task<DashboardStats> GetDashboardStatsAsync(
        Guid businessId, DateTime fromUtc, DateTime toUtcExclusive, DateTime nowUtc, DateTime endOfTodayUtc,
        CancellationToken cancellationToken)
    {
        var all = Appointments.Where(a => a.BusinessId == businessId).ToList();
        var inRange = all.Where(a => a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive).ToList();
        var live = inRange.Where(a => !a.IsCancelled).ToList();
        return Task.FromResult(new DashboardStats(
            inRange.Count(a => a.Status == AppointmentStatus.Confirmed),
            inRange.Count(a => a.Status == AppointmentStatus.Completed),
            inRange.Count(a => a.IsCancelled),
            inRange.Count(a => a.Status == AppointmentStatus.NoShow),
            inRange.Where(a => a.Status == AppointmentStatus.Completed).Sum(a => a.Price),
            all.Count(a => a.Status == AppointmentStatus.Confirmed && a.StartUtc >= nowUtc && a.StartUtc < endOfTodayUtc),
            all.Count(a => a.Status == AppointmentStatus.Confirmed && a.StartUtc >= nowUtc && a.StartUtc < nowUtc.AddDays(7)),
            live.GroupBy(a => a.ServiceId).Select(g => new NameCount(g.Key, g.First().ServiceName, g.Count())).ToList(),
            live.GroupBy(a => a.StaffId).Select(g => new NameCount(g.Key,
                StaffMembers.First(s => s.Id == g.Key).Name, g.Count())).ToList()));
    }

    public void SetExpectedRowVersion(Appointment appointment, byte[] rowVersion)
    {
    }

    // ----- IOutboxRepository -----

    public void Add(EmailOutboxMessage message) => _newOutbox.Add(message);

    Task<IReadOnlyList<EmailOutboxMessage>> IOutboxRepository.GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmailOutboxMessage>>(Outbox.Where(m => ids.Contains(m.Id)).OrderBy(m => m.CreatedAtUtc).ToList());

    public Task<IReadOnlyList<EmailOutboxMessage>> GetPendingAsync(
        int batchSize, int maxAttempts, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EmailOutboxMessage>>(Outbox
            .Where(m => m.SentAtUtc is null && m.Attempts < maxAttempts).OrderBy(m => m.CreatedAtUtc).Take(batchSize).ToList());

    public Task<int> PurgeSentBeforeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken)
    {
        var doomed = Outbox.Where(m => m.SentAtUtc < cutoffUtc).Take(batchSize).ToList();
        doomed.ForEach(m => Outbox.Remove(m));
        return Task.FromResult(doomed.Count);
    }

    // ----- IRefreshTokenRepository -----

    public void Add(RefreshToken token) => _newTokens.Add(token);

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(RefreshTokens.FirstOrDefault(t => t.TokenHash == tokenHash));

    public Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(
        Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RefreshToken>>(RefreshTokens.Where(t => t.UserId == userId && t.IsActive(nowUtc)).ToList());

    public Task<int> PurgeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken)
    {
        var doomed = RefreshTokens.Where(t => t.RevokedAtUtc < cutoffUtc || t.ExpiresAtUtc < cutoffUtc).Take(batchSize).ToList();
        doomed.ForEach(t => RefreshTokens.Remove(t));
        return Task.FromResult(doomed.Count);
    }
}
