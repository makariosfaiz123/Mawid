using Mawid.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Persistence;

/// <summary>Applies migrations, ensures the Owner role exists and seeds demo data, controlled by feature flags.</summary>
public sealed class DatabaseInitializer(
    MawidDbContext db,
    RoleManager<IdentityRole<Guid>> roles,
    IServiceProvider services,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await MigrateAsync(cancellationToken);
        await EnsureRolesAsync();

        if (configuration.GetValue("Features:SeedDemoData", false))
        {
            // Resolved lazily: the seeder needs the application services, which plain persistence setups do not register.
            await services.GetRequiredService<DemoDataSeeder>().SeedAsync(cancellationToken);
        }
    }

    private async Task MigrateAsync(CancellationToken cancellationToken)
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

    private async Task EnsureRolesAsync()
    {
        if (await roles.RoleExistsAsync(Roles.Owner))
        {
            return;
        }

        var created = await roles.CreateAsync(new IdentityRole<Guid>(Roles.Owner) { Id = Guid.CreateVersion7() });
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the Owner role: {string.Join(", ", created.Errors.Select(e => e.Description))}");
        }

        logger.LogInformation("Created the {Role} role", Roles.Owner);
    }
}
