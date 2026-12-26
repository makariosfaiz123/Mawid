using Mawid.Application.Abstractions;
using Mawid.Domain.Repositories;
using Mawid.Infrastructure.Email;
using Mawid.Infrastructure.Identity;
using Mawid.Infrastructure.Persistence;
using Mawid.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;

namespace Mawid.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers persistence, identity, tokens and email.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddPersistence(configuration);
        services.AddIdentityAndTokens(configuration);
        services.AddEmail(configuration);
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

        services.AddScoped<DemoDataSeeder>();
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

    /// <summary>Email: Brevo HTTP API (<c>Brevo</c>), the owner's Gmail through the Gmail API (<c>Gmail</c>), otherwise the in-memory fake sender.</summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<BrevoOptions>(configuration.GetSection(BrevoOptions.SectionName));
        services.AddSingleton<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped<IOutboxDispatcher, OutboxDispatcher>();

        var provider = configuration["Email:Provider"];
        if (string.Equals(provider, "Brevo", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IEmailSender, BrevoEmailSender>(client =>
                {
                    client.BaseAddress = new Uri("https://api.brevo.com/");
                    client.Timeout = Timeout.InfiniteTimeSpan; // the resilience handler enforces the timeouts
                })
                .AddStandardResilienceHandler(ConfigureEmailResilience);
        }
        else if (string.Equals(provider, "Gmail", StringComparison.OrdinalIgnoreCase))
        {
            services.Configure<GmailOptions>(configuration.GetSection(GmailOptions.SectionName));
            services.AddSingleton<GmailAccessTokenProvider>();
            services.AddHttpClient(GmailAccessTokenProvider.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15));
            services.AddHttpClient<IEmailSender, GmailEmailSender>(client =>
                {
                    client.BaseAddress = new Uri("https://gmail.googleapis.com/");
                    client.Timeout = Timeout.InfiniteTimeSpan; // the resilience handler enforces the timeouts
                })
                .AddStandardResilienceHandler(ConfigureEmailResilience);
        }
        else
        {
            services.AddSingleton<FakeEmailSender>();
            services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<FakeEmailSender>());
        }

        return services;
    }

    private static void ConfigureEmailResilience(HttpStandardResilienceOptions options)
    {
        // The host is slow and limited: short attempts, one retry on transient failures.
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
        options.Retry.MaxRetryAttempts = 1;
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(25);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
    }

    public static IServiceCollection AddIdentityAndTokens(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.Configure<SecurityOptions>(configuration.GetSection(SecurityOptions.SectionName));

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.User.AllowedUserNameCharacters = string.Empty; // the user name is the email, validated by the application
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.ProviderName;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<MawidDbContext>()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.ProviderName);

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddSingleton<IManageTokenService, ManageTokenService>();
        return services;
    }
}
