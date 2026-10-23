using Mawid.Domain.Repositories;
using Mawid.Infrastructure.Persistence;
using Mawid.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Mawid.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers persistence (SQL Server) and the repositories.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPersistence(configuration);
        return services;
    }

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
                               ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
        var compatibilityLevel = configuration.GetValue<int?>("Database:CompatibilityLevel");

        services.AddDbContext<MawidDbContext>(options => options.UseSqlServer(
            connectionString,
            sql =>
            {
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
                if (compatibilityLevel is { } level)
                {
                    // Pin when the host runs an older SQL Server than EF's default compatibility level.
                    sql.UseCompatibilityLevel(level);
                }
            }));

        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IBusinessRepository, BusinessRepository>();
        services.AddScoped<IServiceRepository, ServiceRepository>();
        services.AddScoped<IStaffRepository, StaffRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        return services;
    }
}
