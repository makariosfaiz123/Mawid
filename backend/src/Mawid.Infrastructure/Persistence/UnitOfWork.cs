using Mawid.Domain;
using Mawid.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Persistence;

/// <summary>One <c>SaveChangesAsync</c> is one transaction; persistence exceptions are translated to domain ones.</summary>
internal sealed class UnitOfWork(MawidDbContext db) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
        catch (DbUpdateException ex) when (SqlServerUniqueViolationDetector.TryGetViolatedConstraint(ex, out var name))
        {
            throw new UniqueConstraintViolationException(name, ex);
        }
    }

    public void DiscardChanges() => db.ChangeTracker.Clear();
}
