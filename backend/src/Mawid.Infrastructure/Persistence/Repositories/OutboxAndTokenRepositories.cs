using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Persistence.Repositories;

internal sealed class OutboxRepository(MawidDbContext db) : IOutboxRepository
{
    public void Add(EmailOutboxMessage message) => db.EmailOutbox.Add(message);

    public async Task<IReadOnlyList<EmailOutboxMessage>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var idArray = ids.ToArray();
        return await db.EmailOutbox.Where(m => idArray.Contains(m.Id))
            .OrderBy(m => m.CreatedAtUtc).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailOutboxMessage>> GetPendingAsync(
        int batchSize, int maxAttempts, CancellationToken cancellationToken) =>
        await db.EmailOutbox
            .Where(m => m.SentAtUtc == null && m.Attempts < maxAttempts)
            .OrderBy(m => m.CreatedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

    public Task<bool> ExistsSinceAsync(
        EmailKind kind, string toEmail, DateTime sinceUtc, CancellationToken cancellationToken) =>
        db.EmailOutbox.AnyAsync(
            m => m.Kind == kind && m.ToEmail == toEmail && m.CreatedAtUtc >= sinceUtc, cancellationToken);

    public async Task<int> PurgeSentBeforeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken)
    {
        var ids = await db.EmailOutbox.AsNoTracking()
            .Where(m => m.SentAtUtc != null && m.SentAtUtc < cutoffUtc)
            .OrderBy(m => m.SentAtUtc)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        return ids.Count == 0
            ? 0
            : await db.EmailOutbox.Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync(cancellationToken);
    }
}

internal sealed class RefreshTokenRepository(MawidDbContext db) : IRefreshTokenRepository
{
    public void Add(RefreshToken token) => db.RefreshTokens.Add(token);

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(
        Guid userId, DateTime nowUtc, CancellationToken cancellationToken) =>
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc)
            .ToListAsync(cancellationToken);

    public async Task<int> PurgeAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken)
    {
        var ids = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.ExpiresAtUtc < cutoffUtc || (t.RevokedAtUtc != null && t.RevokedAtUtc < cutoffUtc))
            .OrderBy(t => t.CreatedAtUtc)
            .Select(t => t.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        return ids.Count == 0
            ? 0
            : await db.RefreshTokens.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync(cancellationToken);
    }
}
