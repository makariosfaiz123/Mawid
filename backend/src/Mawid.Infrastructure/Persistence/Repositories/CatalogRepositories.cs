using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Persistence.Repositories;

internal sealed class BusinessRepository(MawidDbContext db) : IBusinessRepository
{
    public Task<Business?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Businesses.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<Business?> GetBySlugAsync(string slug, CancellationToken cancellationToken) =>
        db.Businesses.FirstOrDefaultAsync(b => b.Slug == slug, cancellationToken);

    public Task<Business?> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        db.Businesses.FirstOrDefaultAsync(b => b.OwnerUserId == ownerUserId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Business>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var idArray = ids.ToArray();
        return await db.Businesses.Where(b => idArray.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
    }

    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        db.Businesses.AnyAsync(b => b.Slug == slug, cancellationToken);

    public void Add(Business business) => db.Businesses.Add(business);
}

internal sealed class ServiceRepository(MawidDbContext db) : IServiceRepository
{
    public Task<Service?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        db.Services.FirstOrDefaultAsync(s => s.BusinessId == businessId && s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Service>> ListAsync(
        Guid businessId, bool includeInactive, CancellationToken cancellationToken) =>
        await db.Services.AsNoTracking()
            .Where(s => s.BusinessId == businessId && (includeInactive || s.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Service>> GetActiveByIdsAsync(
        Guid businessId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var idArray = ids.ToArray();
        return await db.Services.AsNoTracking()
            .Where(s => s.BusinessId == businessId && s.IsActive && idArray.Contains(s.Id))
            .ToListAsync(cancellationToken);
    }

    public async Task<int> NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken) =>
        (await db.Services.Where(s => s.BusinessId == businessId).MaxAsync(s => (int?)s.SortOrder, cancellationToken) ?? -1) + 1;

    public void Add(Service service) => db.Services.Add(service);
}

internal sealed class StaffRepository(MawidDbContext db) : IStaffRepository
{
    public Task<Staff?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken) =>
        db.StaffMembers.Include(s => s.ServiceLinks)
            .FirstOrDefaultAsync(s => s.BusinessId == businessId && s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Staff>> ListAsync(
        Guid businessId, bool includeInactive, CancellationToken cancellationToken) =>
        await db.StaffMembers.AsNoTracking().Include(s => s.ServiceLinks)
            .Where(s => s.BusinessId == businessId && (includeInactive || s.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Staff>> ListEligibleAsync(
        Guid businessId, Guid serviceId, Guid? staffId, CancellationToken cancellationToken) =>
        await db.StaffMembers.AsNoTracking()
            .Where(s => s.BusinessId == businessId
                        && s.IsActive
                        && s.ServiceLinks.Any(l => l.ServiceId == serviceId)
                        && (staffId == null || s.Id == staffId))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

    public async Task<int> NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken) =>
        (await db.StaffMembers.Where(s => s.BusinessId == businessId).MaxAsync(s => (int?)s.SortOrder, cancellationToken) ?? -1) + 1;

    public async Task<IReadOnlyList<WorkingHour>> GetWorkingHoursAsync(
        IReadOnlyCollection<Guid> staffIds, CancellationToken cancellationToken)
    {
        var ids = staffIds.ToArray();
        return await db.WorkingHours.AsNoTracking().Where(h => ids.Contains(h.StaffId)).ToListAsync(cancellationToken);
    }

    public void AddWorkingHours(IReadOnlyCollection<WorkingHour> hours) => db.WorkingHours.AddRange(hours);

    public async Task ReplaceWorkingHoursAsync(
        Guid staffId, IReadOnlyCollection<WorkingHour> hours, CancellationToken cancellationToken)
    {
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Locking the staff row queues parallel saves, so two schedules can never be merged into one.
            await db.StaffMembers.Where(s => s.Id == staffId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.SortOrder, x => x.SortOrder), cancellationToken);
            await db.WorkingHours.Where(h => h.StaffId == staffId).ExecuteDeleteAsync(cancellationToken);
            foreach (var hour in hours)
            {
                db.Entry(hour).State = EntityState.Added; // also right when a retry runs this again
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyList<TimeOff>> GetTimeOffsAsync(
        IReadOnlyCollection<Guid> staffIds, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var ids = staffIds.ToArray();
        return await db.TimeOffs.AsNoTracking()
            .Where(t => ids.Contains(t.StaffId) && t.StartDate <= to && t.EndDate >= from)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TimeOff>> ListTimeOffAsync(Guid staffId, CancellationToken cancellationToken) =>
        await db.TimeOffs.AsNoTracking().Where(t => t.StaffId == staffId)
            .OrderBy(t => t.StartDate).ToListAsync(cancellationToken);

    public Task<TimeOff?> GetTimeOffAsync(Guid businessId, Guid timeOffId, CancellationToken cancellationToken) =>
        db.TimeOffs.FirstOrDefaultAsync(
            t => t.Id == timeOffId && db.StaffMembers.Any(s => s.Id == t.StaffId && s.BusinessId == businessId),
            cancellationToken);

    public void Add(Staff staff) => db.StaffMembers.Add(staff);

    public void AddTimeOff(TimeOff timeOff) => db.TimeOffs.Add(timeOff);

    public void RemoveTimeOff(TimeOff timeOff) => db.TimeOffs.Remove(timeOff);
}
