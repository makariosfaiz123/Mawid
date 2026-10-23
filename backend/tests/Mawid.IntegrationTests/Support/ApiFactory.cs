using Mawid.Infrastructure.Email;
using Mawid.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Mawid.IntegrationTests.Support;

/// <summary>
/// Hosts the real API in-process against its own throwaway SQL Server database. Runs in the "Testing"
/// environment so appsettings.Development.json never leaks in; every setting is passed explicitly.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string JobsKey = "integration-jobs-key-0123456789-abcdefghij";

    private readonly Dictionary<string, string?> _settings;

    private ApiFactory(Dictionary<string, string?> settings, DateTimeOffset start)
    {
        _settings = settings;
        Time = new FakeTimeProvider(start);
    }

    /// <summary>Controls "now" for the whole app (bookings, tokens, jobs, rate-limit-independent logic).</summary>
    public FakeTimeProvider Time { get; }

    public FakeEmailSender Emails => Services.GetRequiredService<FakeEmailSender>();

    public static async Task<ApiFactory> CreateAsync(Action<Dictionary<string, string?>>? configure = null, bool withDatabase = true, DateTimeOffset? start = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "integration-test-signing-key-at-least-32-bytes",
            ["Security:ManageTokenKey"] = "integration-manage-token-key-at-least-32",
            ["Jobs:Key"] = JobsKey,
            ["App:PublicWebBaseUrl"] = "https://web.test",
            ["Cors:AllowedOrigins:0"] = "http://localhost:3000",
            ["Features:ExposeApiDocs"] = "true",
            ["Features:SeedDemoData"] = "false",
            ["RateLimiting:Enabled"] = "false",
            ["Logging:WriteToFile"] = "false",
        };

        if (withDatabase)
        {
            settings["ConnectionStrings:Default"] = await SqlServerHost.NewDatabaseConnectionStringAsync("api");
        }
        else
        {
            // Nothing listens here: proves endpoints (like /health) never touch the database.
            settings["ConnectionStrings:Default"] =
                "Server=127.0.0.1,1;Database=none;User Id=x;Password=x;Connect Timeout=1;TrustServerCertificate=True;Encrypt=False";
            settings["Features:InitializeDatabase"] = "false";
        }

        configure?.Invoke(settings);
        return new ApiFactory(settings, start ?? DateTimeOffset.UtcNow);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }

    public ApiClient CreateApiClient() => new(CreateClient());

    /// <summary>A fixed, weekday-independent "now": Sunday 2026-11-01 08:00 in Cairo (UTC+2).</summary>
    public static readonly DateTimeOffset SundayMorning = new(2026, 11, 1, 6, 0, 0, TimeSpan.Zero);

    public async Task<T> QueryDbAsync<T>(Func<MawidDbContext, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<MawidDbContext>());
    }

    public Task<ApiResult> RunJobsAsync(string? key = JobsKey)
    {
        var client = CreateApiClient();
        return client.SendAsync(HttpMethod.Post, "/internal/jobs/run", null, key is null ? [] : [("X-Job-Key", key)]);
    }
}
