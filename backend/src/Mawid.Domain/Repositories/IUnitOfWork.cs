namespace Mawid.Domain.Repositories;

public interface IUnitOfWork
{
    /// <summary>
    /// Persists all pending changes in one transaction.
    /// </summary>
    /// <exception cref="UniqueConstraintViolationException">A unique index or primary key rejected the write.</exception>
    /// <exception cref="ConcurrencyConflictException">A RowVersion check failed.</exception>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Forgets every pending change (used to retry after a failed save).</summary>
    void DiscardChanges();
}
