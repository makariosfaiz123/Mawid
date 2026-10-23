using Mawid.Application.Dtos;
using Mawid.IntegrationTests.Support;

namespace Mawid.IntegrationTests.Auth;

public sealed class AuthApiTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public async Task InitializeAsync() => _factory = await ApiFactory.CreateAsync();

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static string NewEmail() => $"auth-{Scenario.UniqueSuffix()}@example.com";

    [Fact]
    public async Task Register_returns_tokens_and_the_user()
    {
        var email = NewEmail();

        var result = await _factory.CreateApiClient().PostAsync("/api/v1/auth/register", new { email, password = "Passw0rd1", fullName = "Omar Owner" });

        result.Status.ShouldBe(201, result.ToString());
        var auth = result.Json<AuthResponse>();
        auth.User.Email.ShouldBe(email);
        auth.User.FullName.ShouldBe("Omar Owner");
        auth.AccessToken.ShouldNotBeNullOrEmpty();
        auth.RefreshToken.ShouldNotBeNullOrEmpty();
        auth.AccessTokenExpiresAtUtc.ShouldBe(_factory.Time.GetUtcNow().UtcDateTime.AddMinutes(15), TimeSpan.FromSeconds(2));
        auth.RefreshTokenExpiresAtUtc.ShouldBe(_factory.Time.GetUtcNow().UtcDateTime.AddDays(7), TimeSpan.FromSeconds(2));
        result.Header("Set-Cookie").ShouldBeNull(); // the API never sets cookies
    }

    [Fact]
    public async Task Register_rejects_weak_passwords_bad_emails_and_duplicates()
    {
        var client = _factory.CreateApiClient();
        var email = NewEmail();
        await client.PostAsync("/api/v1/auth/register", new { email, password = "Passw0rd1", fullName = "Omar Owner" });

        var duplicate = await client.PostAsync("/api/v1/auth/register", new { email = email.ToUpperInvariant(), password = "Passw0rd1", fullName = "Other" });
        var noDigit = await client.PostAsync("/api/v1/auth/register", new { email = NewEmail(), password = "nodigitshere", fullName = "Omar" });
        var tooShort = await client.PostAsync("/api/v1/auth/register", new { email = NewEmail(), password = "abc1", fullName = "Omar" });
        var badEmail = await client.PostAsync("/api/v1/auth/register", new { email = "not-an-email", password = "Passw0rd1", fullName = "Omar" });

        duplicate.Status.ShouldBe(409);
        duplicate.Code.ShouldBe("email_taken");
        noDigit.Code.ShouldBe("validation_failed");
        tooShort.Code.ShouldBe("validation_failed");
        badEmail.Code.ShouldBe("validation_failed");
    }

    [Fact]
    public async Task Login_works_and_wrong_credentials_are_indistinguishable()
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);
        var client = _factory.CreateApiClient();

        var ok = await client.PostAsync("/api/v1/auth/login", new { email, password = "Passw0rd1" });
        var wrong = await client.PostAsync("/api/v1/auth/login", new { email, password = "Wrong-pass9" });
        var unknown = await client.PostAsync("/api/v1/auth/login", new { email = NewEmail(), password = "Passw0rd1" });

        ok.Status.ShouldBe(200);
        wrong.Status.ShouldBe(401);
        wrong.Code.ShouldBe("invalid_credentials");
        unknown.Status.ShouldBe(401);
        unknown.Raw.Replace(unknown.Element.GetProperty("traceId").GetString()!, "")
            .ShouldBe(wrong.Raw.Replace(wrong.Element.GetProperty("traceId").GetString()!, ""));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_with_423()
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);
        var client = _factory.CreateApiClient();

        var statuses = new List<int>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            statuses.Add((await client.PostAsync("/api/v1/auth/login", new { email, password = "Wrong-pass9" })).Status);
        }

        var withRightPassword = await client.PostAsync("/api/v1/auth/login", new { email, password = "Passw0rd1" });

        statuses.ShouldBe([401, 401, 401, 401, 423]);
        withRightPassword.Status.ShouldBe(423);
        withRightPassword.Code.ShouldBe("account_locked");
    }

    [Fact]
    public async Task Refresh_rotates_tokens_and_a_reused_token_revokes_the_whole_family()
    {
        var (_, first, _) = await Scenario.RegisterOwnerAsync(_factory);
        var client = _factory.CreateApiClient();

        var rotated = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        rotated.Status.ShouldBe(200, rotated.ToString());
        var second = rotated.Json<AuthResponse>();
        second.RefreshToken.ShouldNotBe(first.RefreshToken);
        second.User.Id.ShouldBe(first.User.Id);

        // The new access token works.
        client.AccessToken = second.AccessToken;
        (await client.GetAsync("/api/v1/auth/me")).Status.ShouldBe(200);

        // Replaying the old refresh token is treated as theft: the new one dies too.
        var reuse = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        reuse.Status.ShouldBe(401);
        reuse.Code.ShouldBe("refresh_token_invalid");
        var newOneNow = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = second.RefreshToken });
        newOneNow.Status.ShouldBe(401);
        newOneNow.Code.ShouldBe("refresh_token_invalid");
    }

    [Fact]
    public async Task Unknown_refresh_tokens_are_rejected()
    {
        var result = await _factory.CreateApiClient().PostAsync("/api/v1/auth/refresh", new { refreshToken = "never-issued" });

        result.Status.ShouldBe(401);
        result.Code.ShouldBe("refresh_token_invalid");
        (await _factory.CreateApiClient().PostAsync("/api/v1/auth/refresh", new { })).Code.ShouldBe("validation_failed");
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token_and_is_always_204()
    {
        var (client, auth, _) = await Scenario.RegisterOwnerAsync(_factory);

        var logout = await client.PostAsync("/api/v1/auth/logout", new { refreshToken = auth.RefreshToken });
        var again = await client.PostAsync("/api/v1/auth/logout", new { refreshToken = auth.RefreshToken });
        var unknown = await client.PostAsync("/api/v1/auth/logout", new { refreshToken = "never-issued" });
        var refresh = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = auth.RefreshToken });

        logout.Status.ShouldBe(204);
        again.Status.ShouldBe(204);
        unknown.Status.ShouldBe(204);
        refresh.Status.ShouldBe(401);
    }

    [Fact]
    public async Task An_expired_access_token_is_401_until_refreshed()
    {
        var (client, auth, _) = await Scenario.RegisterOwnerAsync(_factory);
        (await client.GetAsync("/api/v1/auth/me")).Status.ShouldBe(200);

        _factory.Time.Advance(TimeSpan.FromMinutes(14));
        (await client.GetAsync("/api/v1/auth/me")).Status.ShouldBe(200); // still inside the 15-minute lifetime

        _factory.Time.Advance(TimeSpan.FromMinutes(2)); // 16 minutes: beyond lifetime + 30 s skew
        var expired = await client.GetAsync("/api/v1/auth/me");
        expired.Status.ShouldBe(401);
        expired.Code.ShouldBe("unauthorized");

        var refreshed = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        client.AccessToken = refreshed.Json<AuthResponse>().AccessToken;
        (await client.GetAsync("/api/v1/auth/me")).Status.ShouldBe(200);
    }

    [Fact]
    public async Task An_expired_refresh_token_is_rejected()
    {
        var (client, auth, _) = await Scenario.RegisterOwnerAsync(_factory);

        _factory.Time.Advance(TimeSpan.FromDays(7).Add(TimeSpan.FromMinutes(1)));

        var result = await client.PostAsync("/api/v1/auth/refresh", new { refreshToken = auth.RefreshToken });
        result.Status.ShouldBe(401);
        result.Code.ShouldBe("refresh_token_invalid");
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        await using var other = await ApiFactory.CreateAsync(c => c["Jwt:Key"] = "a-completely-different-signing-key-of-32-bytes!");
        var (foreign, _, _) = await Scenario.RegisterOwnerAsync(other);
        var client = _factory.CreateApiClient();
        client.AccessToken = foreign.AccessToken;

        (await client.GetAsync("/api/v1/auth/me")).Status.ShouldBe(401);
    }

    [Fact]
    public async Task Me_reports_whether_the_owner_has_a_business()
    {
        var salon = await Scenario.CreateSalonAsync(_factory);

        var me = (await salon.Owner.GetAsync("/api/v1/auth/me")).Json<MeResponse>();

        me.HasBusiness.ShouldBeTrue();
        me.Business!.Slug.ShouldBe(salon.Slug);
        me.User.Email.ShouldBe(salon.Email);
    }

    [Fact]
    public async Task A_token_without_the_Owner_role_is_forbidden()
    {
        // Hand-craft a validly signed token that carries no role.
        var handler = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler();
        var token = handler.CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", Guid.NewGuid().ToString())]),
            Issuer = "mawid-api",
            Audience = "mawid-web",
            Expires = _factory.Time.GetUtcNow().UtcDateTime.AddMinutes(10),
            NotBefore = _factory.Time.GetUtcNow().UtcDateTime.AddMinutes(-1),
            SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                    System.Text.Encoding.UTF8.GetBytes("integration-test-signing-key-at-least-32-bytes")),
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256),
        });
        var client = _factory.CreateApiClient();
        client.AccessToken = token;

        var result = await client.GetAsync("/api/v1/owner/business");

        result.Status.ShouldBe(403);
        result.Code.ShouldBe("forbidden");
    }
}
