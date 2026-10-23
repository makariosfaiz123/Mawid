using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Persistence;

/// <summary>Applies migrations (and, later, seed data) at startup, controlled by feature flags.</summary>
public sealed class DatabaseInitializer(
    MawidDbContext db,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Features:RunMigrationsOnStartup", true))
        {
            logger.LogInformation("Startup migrations are disabled (Features:RunMigrationsOnStartup=false)");
            return;
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("Database schema is up to date");
            return;
        }

        logger.LogInformation("Applying {Count} pending migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await db.Database.MigrateAsync(cancellationToken);
    }
}
