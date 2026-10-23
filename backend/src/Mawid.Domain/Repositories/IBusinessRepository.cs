using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public interface IBusinessRepository
{
    Task<Business?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Business?> GetBySlugAsync(string slug, CancellationToken cancellationToken);

    Task<Business?> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, Business>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);

    void Add(Business business);
}
