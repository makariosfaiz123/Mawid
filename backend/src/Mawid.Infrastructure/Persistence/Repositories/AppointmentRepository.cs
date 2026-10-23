using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Persistence.Repositories;

internal sealed class AppointmentRepository(MawidDbContext db) : IAppointmentRepository
{
    public void Add(Appointment appointment) => db.Appointments.Add(appointment);

    public Task<Appointment?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        db.Appointments.Include(a => a.Slots).Include(a => a.Staff)
            .FirstOrDefaultAsync(a => a.BusinessId == businessId && a.Id == id, cancellationToken);

    public Task<Appointment?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Appointments.Include(a => a.Slots).Include(a => a.Staff)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<Appointment?> GetByIdempotencyKeyAsync(
        Guid businessId, string idempotencyKey, CancellationToken cancellationToken) =>
        db.Appointments.AsNoTracking().Include(a => a.Staff)
            .FirstOrDefaultAsync(a => a.BusinessId == businessId && a.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<int> CountUpcomingConfirmedForPhoneAsync(
        Guid businessId, string phone, DateTime nowUtc, CancellationToken cancellationToken) =>
        db.Appointments.CountAsync(
            a => a.BusinessId == businessId
                 && a.CustomerPhone == phone
                 && a.Status == AppointmentStatus.Confirmed
                 && a.StartUtc > nowUtc,
            cancellationToken);

    public async Task<IReadOnlyList<AppointmentSlot>> GetSlotsAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken)
    {
        var ids = staffIds.ToArray();
        return await db.AppointmentSlots.AsNoTracking()
            .Where(s => ids.Contains(s.StaffId) && s.SlotStartUtc >= fromUtc && s.SlotStartUtc < toUtcExclusive)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountActiveByStaffAsync(
        IReadOnlyCollection<Guid> staffIds, DateTime fromUtc, DateTime toUtcExclusive, CancellationToken cancellationToken)
    {
        var ids = staffIds.ToArray();
        return await db.Appointments.AsNoTracking()
            .Where(a => ids.Contains(a.StaffId)
                        && a.Status != AppointmentStatus.CancelledByCustomer
                        && a.Status != AppointmentStatus.CancelledByOwner
                        && a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive)
            .GroupBy(a => a.StaffId)
            .Select(g => new { StaffId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StaffId, x => x.Count, cancellationToken);
    }

    public async Task<(IReadOnlyList<Appointment> Items, int TotalCount)> ListAsync(
        AppointmentQuery query, CancellationToken cancellationToken)
    {
        var filtered = db.Appointments.AsNoTracking()
            .Where(a => a.BusinessId == query.BusinessId
                        && a.StartUtc >= query.FromUtc && a.StartUtc < query.ToUtcExclusive
                        && (query.StaffId == null || a.StaffId == query.StaffId)
                        && (query.Status == null || a.Status == query.Status));

        var total = await filtered.CountAsync(cancellationToken);
        var items = await filtered.Include(a => a.Staff)
            .OrderBy(a => a.StartUtc).ThenBy(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<bool> HasUpcomingConfirmedForServiceAsync(
        Guid serviceId, DateTime nowUtc, CancellationToken cancellationToken) =>
        db.Appointments.AnyAsync(
            a => a.ServiceId == serviceId && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc,
            cancellationToken);

    public Task<bool> HasUpcomingConfirmedForStaffAsync(
        Guid staffId, DateTime nowUtc, CancellationToken cancellationToken) =>
        db.Appointments.AnyAsync(
            a => a.StaffId == staffId && a.Status == AppointmentStatus.Confirmed && a.StartUtc > nowUtc,
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetUpcomingConfirmedIdsAsync(
        Guid staffId, DateTime fromUtc, DateTime toUtcExclusive, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.Appointments.AsNoTracking()
            .Where(a => a.StaffId == staffId
                        && a.Status == AppointmentStatus.Confirmed
                        && a.StartUtc > nowUtc
                        && a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive)
            .OrderBy(a => a.StartUtc)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Appointment>> GetReminderCandidatesAsync(
        DateTime nowUtc, int batchSize, CancellationToken cancellationToken)
    {
        var horizon = nowUtc.AddHours(24);
        return await db.Appointments.Include(a => a.Staff)
            .Where(a => a.Status == AppointmentStatus.Confirmed
                        && a.ReminderQueuedAtUtc == null
                        && a.StartUtc > nowUtc && a.StartUtc <= horizon
                        && a.StartUtc > a.CreatedAtUtc.AddHours(24)
                        && a.CustomerEmail != null)
            .OrderBy(a => a.StartUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<DashboardStats> GetDashboardStatsAsync(
        Guid businessId,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        DateTime nowUtc,
        DateTime endOfTodayUtc,
        CancellationToken cancellationToken)
    {
        var inRange = db.Appointments.AsNoTracking()
            .Where(a => a.BusinessId == businessId && a.StartUtc >= fromUtc && a.StartUtc < toUtcExclusive);

        var byStatus = await inRange
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Revenue = g.Sum(a => a.Price) })
            .ToListAsync(cancellationToken);

        int Count(AppointmentStatus status) => byStatus.Where(x => x.Status == status).Sum(x => x.Count);

        var upcoming = db.Appointments.AsNoTracking()
            .Where(a => a.BusinessId == businessId && a.Status == AppointmentStatus.Confirmed && a.StartUtc >= nowUtc);
        var upcomingToday = await upcoming.CountAsync(a => a.StartUtc < endOfTodayUtc, cancellationToken);
        var weekEnd = nowUtc.AddDays(7);
        var next7Days = await upcoming.CountAsync(a => a.StartUtc < weekEnd, cancellationToken);

        var live = inRange.Where(a => a.Status != AppointmentStatus.CancelledByCustomer
                                      && a.Status != AppointmentStatus.CancelledByOwner);
        var byService = await live
            .GroupBy(a => a.ServiceId)
            .Select(g => new { Id = g.Key, Name = g.Max(a => a.ServiceName) ?? string.Empty, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var staffCounts = await live
            .GroupBy(a => a.StaffId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var staffIds = staffCounts.Select(s => s.Id).ToArray();
        var staffNames = await db.StaffMembers.AsNoTracking()
            .Where(s => staffIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);

        return new DashboardStats(
            Count(AppointmentStatus.Confirmed),
            Count(AppointmentStatus.Completed),
            Count(AppointmentStatus.CancelledByCustomer) + Count(AppointmentStatus.CancelledByOwner),
            Count(AppointmentStatus.NoShow),
            byStatus.Where(x => x.Status == AppointmentStatus.Completed).Sum(x => x.Revenue),
            upcomingToday,
            next7Days,
            byService.OrderByDescending(s => s.Count).ThenBy(s => s.Name)
                .Select(s => new NameCount(s.Id, s.Name, s.Count)).ToList(),
            staffCounts.Select(s => new NameCount(s.Id, staffNames.GetValueOrDefault(s.Id, string.Empty), s.Count))
                .OrderByDescending(s => s.Count).ThenBy(s => s.Name).ToList());
    }

    public void SetExpectedRowVersion(Appointment appointment, byte[] rowVersion) =>
        db.Entry(appointment).Property(a => a.RowVersion).OriginalValue = rowVersion;
}
