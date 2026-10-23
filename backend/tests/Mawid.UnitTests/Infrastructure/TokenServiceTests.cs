using Mawid.Application.Abstractions;
using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Mawid.UnitTests.Support;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace Mawid.UnitTests.Infrastructure;

public sealed class TokenServiceTests
{
    private const string Key = "unit-test-signing-key-at-least-32-bytes-long!";

    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 1, 6, 0, 0, TimeSpan.Zero));
    private readonly AuthUser _user = new(Guid.NewGuid(), "owner@example.com", "Omar Owner");
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly TokenService _tokens;

    public TokenServiceTests()
    {
        _identity.FindByIdAsync(_user.Id, Arg.Any<CancellationToken>()).Returns(_user);
        _tokens = new TokenService(
            Options.Create(new JwtOptions { Key = Key, Issuer = "mawid-api", Audience = "mawid-web" }),
            _store, _store, _identity, _time);
    }

    [Fact]
    public async Task Issue_returns_a_signed_access_token_with_the_expected_claims_and_lifetimes()
    {
        var pair = await _tokens.IssueAsync(_user, default);

        pair.AccessTokenExpiresAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime.AddMinutes(15));
        pair.RefreshTokenExpiresAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime.AddDays(7));

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(pair.AccessToken, new TokenValidationParameters
        {
            ValidIssuer = "mawid-api",
            ValidAudience = "mawid-web",
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(Key)),
            ValidateLifetime = false,
            NameClaimType = "name",
            RoleClaimType = "role",
        });
        result.IsValid.ShouldBeTrue();
        var jwt = (JsonWebToken)result.SecurityToken;
        jwt.GetClaim("sub").Value.ShouldBe(_user.Id.ToString());
        jwt.GetClaim("email").Value.ShouldBe("owner@example.com");
        jwt.GetClaim("name").Value.ShouldBe("Omar Owner");
        jwt.GetClaim("role").Value.ShouldBe("Owner");
        jwt.GetClaim("jti").Value.ShouldNotBeNullOrEmpty();
        jwt.ValidTo.ShouldBe(pair.AccessTokenExpiresAtUtc);
        jwt.Claims.ShouldNotContain(c => c.Type == "businessId");
    }

    [Fact]
    public async Task A_token_signed_with_another_key_or_audience_is_rejected()
    {
        var pair = await _tokens.IssueAsync(_user, default);
        var handler = new JsonWebTokenHandler();

        var wrongKey = await handler.ValidateTokenAsync(pair.AccessToken, new TokenValidationParameters
        {
            ValidIssuer = "mawid-api",
            ValidAudience = "mawid-web",
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes("another-key-another-key-another-key-123")),
            ValidateLifetime = false,
        });
        var wrongAudience = await handler.ValidateTokenAsync(pair.AccessToken, new TokenValidationParameters
        {
            ValidIssuer = "mawid-api",
            ValidAudience = "someone-else",
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(Key)),
            ValidateLifetime = false,
        });

        wrongKey.IsValid.ShouldBeFalse();
        wrongAudience.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task Only_the_hash_of_the_refresh_token_is_stored()
    {
        var pair = await _tokens.IssueAsync(_user, default);

        var stored = _store.RefreshTokens.ShouldHaveSingleItem();
        stored.TokenHash.ShouldBe(TokenService.Hash(pair.RefreshToken));
        stored.TokenHash.Length.ShouldBe(64);
        stored.TokenHash.ShouldNotBe(pair.RefreshToken);
        pair.RefreshToken.Length.ShouldBeGreaterThan(80); // 64 random bytes, Base64Url
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_the_old_one_stops_working()
    {
        var first = await _tokens.IssueAsync(_user, default);
        _time.Advance(TimeSpan.FromMinutes(5));

        var rotated = (await _tokens.RefreshAsync(first.RefreshToken, default)).ShouldSucceed();

        rotated.User.ShouldBe(_user);
        rotated.Tokens.RefreshToken.ShouldNotBe(first.RefreshToken);
        var old = _store.RefreshTokens.Single(t => t.TokenHash == TokenService.Hash(first.RefreshToken));
        old.IsRevoked.ShouldBeTrue();
        var successor = _store.RefreshTokens.Single(t => t.TokenHash == TokenService.Hash(rotated.Tokens.RefreshToken));
        old.ReplacedByTokenId.ShouldBe(successor.Id);
        successor.IsActive(_time.GetUtcNow().UtcDateTime).ShouldBeTrue();
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_every_active_token_of_the_user()
    {
        var first = await _tokens.IssueAsync(_user, default);
        var second = (await _tokens.RefreshAsync(first.RefreshToken, default)).ShouldSucceed().Tokens;
        var otherDevice = await _tokens.IssueAsync(_user, default);

        var reuse = await _tokens.RefreshAsync(first.RefreshToken, default);

        reuse.ShouldFailWith("refresh_token_invalid");
        var now = _time.GetUtcNow().UtcDateTime;
        _store.RefreshTokens.ShouldAllBe(t => !t.IsActive(now));
        (await _tokens.RefreshAsync(second.RefreshToken, default)).ShouldFailWith("refresh_token_invalid");
        (await _tokens.RefreshAsync(otherDevice.RefreshToken, default)).ShouldFailWith("refresh_token_invalid");
    }

    [Fact]
    public async Task Unknown_and_expired_tokens_are_invalid()
    {
        var pair = await _tokens.IssueAsync(_user, default);

        (await _tokens.RefreshAsync("never-issued", default)).ShouldFailWith("refresh_token_invalid");

        _time.Advance(TimeSpan.FromDays(7));
        (await _tokens.RefreshAsync(pair.RefreshToken, default)).ShouldFailWith("refresh_token_invalid");
    }

    [Fact]
    public async Task A_token_of_a_deleted_user_is_invalid()
    {
        var pair = await _tokens.IssueAsync(_user, default);
        _identity.FindByIdAsync(_user.Id, Arg.Any<CancellationToken>()).Returns((AuthUser?)null);

        (await _tokens.RefreshAsync(pair.RefreshToken, default)).ShouldFailWith("refresh_token_invalid");
    }

    [Fact]
    public async Task Logout_revokes_only_the_presented_token_and_ignores_unknown_ones()
    {
        var phone = await _tokens.IssueAsync(_user, default);
        var laptop = await _tokens.IssueAsync(_user, default);

        await _tokens.RevokeAsync(phone.RefreshToken, default);
        await _tokens.RevokeAsync("never-issued", default);
        await _tokens.RevokeAsync(phone.RefreshToken, default);

        (await _tokens.RefreshAsync(laptop.RefreshToken, default)).ShouldSucceed();
        (await _tokens.RefreshAsync(phone.RefreshToken, default)).ShouldFailWith("refresh_token_invalid");
    }

    [Fact]
    public async Task A_lost_rotation_race_is_invalid_without_revoking_the_family()
    {
        var pair = await _tokens.IssueAsync(_user, default);
        _store.BeforeSave = () => throw new ConcurrencyConflictException(new InvalidOperationException("raced"));

        var result = await _tokens.RefreshAsync(pair.RefreshToken, default);

        result.ShouldFailWith("refresh_token_invalid");
        _store.RefreshTokens.Count.ShouldBe(1); // no successor was stored, and the family was not revoked wholesale
    }

    [Fact]
    public void Options_validation_reports_a_short_signing_key()
    {
        new JwtOptions { Key = "too-short" }.Validate().ShouldContain(p => p.Contains("Jwt:Key"));
        new JwtOptions { Key = Key }.Validate().ShouldBeEmpty();
    }
}
