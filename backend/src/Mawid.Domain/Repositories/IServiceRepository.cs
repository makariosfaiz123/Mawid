using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public interface IServiceRepository
{
    /// <summary>Tracked. Returns null when the service does not belong to the business.</summary>
    Task<Service?> GetAsync(Guid businessId, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Service>> ListAsync(Guid businessId, bool includeInactive, CancellationToken cancellationToken);

    /// <summary>Returns only the services that exist, are active, and belong to the business.</summary>
    Task<IReadOnlyList<Service>> GetActiveByIdsAsync(
        Guid businessId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<int> NextSortOrderAsync(Guid businessId, CancellationToken cancellationToken);

    void Add(Service service);
}
