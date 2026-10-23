using Mawid.Infrastructure.Email;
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

    private ApiFactory(Dictionary<string, string?> settings) => _settings = settings;

    /// <summary>Controls "now" for the whole app (bookings, tokens, jobs, rate-limit-independent logic).</summary>
    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public FakeEmailSender Emails => Services.GetRequiredService<FakeEmailSender>();

    public static async Task<ApiFactory> CreateAsync(Action<Dictionary<string, string?>>? configure = null, bool withDatabase = true)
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
        return new ApiFactory(settings);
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
}
