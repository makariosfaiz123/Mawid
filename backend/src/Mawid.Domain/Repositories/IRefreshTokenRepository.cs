using Mawid.Domain.Entities;

namespace Mawid.Domain.Repositories;

public interface IRefreshTokenRepository
{
    void Add(RefreshToken token);

    /// <summary>Tracked.</summary>
    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Tracked: every token of the user that is neither revoked nor expired.</summary>
    Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(
        Guid userId, DateTime nowUtc, CancellationToken cancellationToken);

    /// <summary>Deletes tokens revoked or expired before the cutoff (up to <paramref name="batchSize"/>).</summary>
    Task<int> PurgeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken);
}
