using Mawid.Application.Abstractions;
using Mawid.Domain.Repositories;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Mawid.Infrastructure.Persistence;
using Mawid.IntegrationTests.Support;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Mawid.IntegrationTests.Auth;

/// <summary>Identity + token services against a real SQL Server (no HTTP layer).</summary>
public sealed class IdentityAndTokenTests : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private ServiceProvider _provider = null!;

    public async Task InitializeAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = await SqlServerHost.NewDatabaseConnectionStringAsync("auth"),
                ["Jwt:Key"] = "integration-test-signing-key-at-least-32-bytes",
                ["Security:ManageTokenKey"] = "integration-manage-token-key-at-least-32",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_time);
        services.AddInfrastructure(configuration);
        services.AddSingleton<IConfiguration>(configuration);
        _provider = services.BuildServiceProvider();

        await using var scope = _provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(default);
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    private static string NewEmail() => $"owner-{Guid.NewGuid():N}@example.com";

    private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<AuthUser> RegisterAsync(string email, string password = "Passw0rd!") =>
        InScopeAsync(async sp => (await sp.GetRequiredService<IIdentityService>().RegisterAsync(email, password, "Test Owner", default)).ShouldSucceed());

    [Fact]
    public async Task Startup_creates_the_Owner_role_and_registration_assigns_it()
    {
        var user = await RegisterAsync(NewEmail());

        await using var scope = _provider.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        (await roles.RoleExistsAsync("Owner")).ShouldBeTrue();
        (await users.IsInRoleAsync((await users.FindByIdAsync(user.Id.ToString()))!, "Owner")).ShouldBeTrue();
    }

    [Fact]
    public async Task Register_then_login_round_trips_and_password_rules_apply()
    {
        var email = NewEmail();
        var registered = await RegisterAsync(email);

        var login = await InScopeAsync(sp => sp.GetRequiredService<IIdentityService>().ValidateCredentialsAsync(email, "Passw0rd!", default));

        login.ShouldSucceed().Id.ShouldBe(registered.Id);
        login.Value.FullName.ShouldBe("Test Owner");

        var weak = await InScopeAsync(sp => sp.GetRequiredService<IIdentityService>().RegisterAsync(NewEmail(), "nodigits", "Weak", default));
        weak.ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task A_duplicate_email_is_email_taken_case_insensitively()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        var again = await InScopeAsync(sp => sp.GetRequiredService<IIdentityService>().RegisterAsync(email.ToUpperInvariant(), "Passw0rd!", "Again", default));

        again.ShouldFailWith("email_taken");
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_give_the_same_answer()
    {
        var email = NewEmail();
        await RegisterAsync(email);

        var wrongPassword = await InScopeAsync(sp => sp.GetRequiredService<IIdentityService>().ValidateCredentialsAsync(email, "Wrong-pass1", default));
        var unknown = await InScopeAsync(sp => sp.GetRequiredService<IIdentityService>().ValidateCredentialsAsync(NewEmail(), "Passw0rd!", default));

        wrongPassword.ShouldFailWith("invalid_credentials");
        unknown.ShouldFailWith("invalid_credentials");
        wrongPassword.Error!.Title.ShouldBe(unknown.Error!.Title);
        wrongPassword.Error.Detail.ShouldBe(unknown.Error.Detail);
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account_even_for_the_right_password()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var identity = (IServiceProvider sp) => sp.GetRequiredService<IIdentityService>();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            (await InScopeAsync(sp => identity(sp).ValidateCredentialsAsync(email, "Wrong-pass1", default))).ShouldFailWith("invalid_credentials");
        }

        (await InScopeAsync(sp => identity(sp).ValidateCredentialsAsync(email, "Wrong-pass1", default))).ShouldFailWith("account_locked");
        (await InScopeAsync(sp => identity(sp).ValidateCredentialsAsync(email, "Passw0rd!", default))).ShouldFailWith("account_locked");
    }

    [Fact]
    public async Task A_successful_login_resets_the_failure_counter()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var identity = (IServiceProvider sp) => sp.GetRequiredService<IIdentityService>();

        for (var round = 0; round < 3; round++)
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                await InScopeAsync(sp => identity(sp).ValidateCredentialsAsync(email, "Wrong-pass1", default));
            }

            (await InScopeAsync(sp => identity(sp).ValidateCredentialsAsync(email, "Passw0rd!", default))).ShouldSucceed();
        }
    }

    [Fact]
    public async Task Refresh_rotation_and_reuse_detection_work_against_the_database()
    {
        var user = await RegisterAsync(NewEmail());
        var first = await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().IssueAsync(user, default));

        var second = (await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(first.RefreshToken, default))).ShouldSucceed();
        second.User.Id.ShouldBe(user.Id);

        // Replaying the rotated token is treated as theft: the whole family dies.
        (await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(first.RefreshToken, default))).ShouldFailWith("refresh_token_invalid");
        (await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(second.Tokens.RefreshToken, default))).ShouldFailWith("refresh_token_invalid");
    }

    [Fact]
    public async Task Two_parallel_refreshes_with_the_same_token_produce_exactly_one_successor()
    {
        var user = await RegisterAsync(NewEmail());
        var pair = await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().IssueAsync(user, default));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(pair.RefreshToken, default))));

        results.Count(r => r.IsSuccess).ShouldBe(1);
        results.Where(r => r.IsFailure).ShouldAllBe(r => r.Error!.Code == "refresh_token_invalid");
    }

    [Fact]
    public async Task Expired_refresh_tokens_are_rejected_and_purged_after_30_days()
    {
        var user = await RegisterAsync(NewEmail());
        var pair = await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().IssueAsync(user, default));

        _time.Advance(TimeSpan.FromDays(7).Add(TimeSpan.FromSeconds(1)));
        (await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(pair.RefreshToken, default))).ShouldFailWith("refresh_token_invalid");

        var cutoffNow = _time.GetUtcNow().UtcDateTime.AddDays(-30);
        (await InScopeAsync(sp => sp.GetRequiredService<IRefreshTokenRepository>().PurgeAsync(cutoffNow, 500, default))).ShouldBe(0);

        _time.Advance(TimeSpan.FromDays(31));
        var purged = await InScopeAsync(sp =>
            sp.GetRequiredService<IRefreshTokenRepository>().PurgeAsync(_time.GetUtcNow().UtcDateTime.AddDays(-30), 500, default));
        purged.ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Logout_revokes_the_token_in_the_database()
    {
        var user = await RegisterAsync(NewEmail());
        var pair = await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().IssueAsync(user, default));

        await InScopeAsync(async sp =>
        {
            await sp.GetRequiredService<ITokenService>().RevokeAsync(pair.RefreshToken, default);
            return 0;
        });

        (await InScopeAsync(sp => sp.GetRequiredService<ITokenService>().RefreshAsync(pair.RefreshToken, default))).ShouldFailWith("refresh_token_invalid");
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
        (await db.RefreshTokens.AnyAsync(t => t.UserId == user.Id && t.RevokedAtUtc != null)).ShouldBeTrue();
    }

    [Fact]
    public async Task The_initializer_is_idempotent()
    {
        await using var scope = _provider.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();

        await initializer.InitializeAsync(default);
        await initializer.InitializeAsync(default);

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        roles.Roles.Count(r => r.Name == "Owner").ShouldBe(1);
    }
}
