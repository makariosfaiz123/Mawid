using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public interface IOutboxRepository
{
    void Add(EmailOutboxMessage message);

    /// <summary>Tracked, oldest first.</summary>
    Task<IReadOnlyList<EmailOutboxMessage>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Tracked: unsent messages with fewer than <paramref name="maxAttempts"/> attempts, oldest first.</summary>
    Task<IReadOnlyList<EmailOutboxMessage>> GetPendingAsync(
        int batchSize, int maxAttempts, CancellationToken cancellationToken);

    /// <summary>Deletes up to <paramref name="batchSize"/> rows sent before the cutoff; returns the count.</summary>
    Task<int> PurgeSentBeforeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken);
}
