using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Mawid.Infrastructure.Identity;

/// <summary>
/// Issues HS256 access tokens and rotating refresh tokens. The raw refresh token is returned once and only its
/// SHA-256 hash is stored; presenting an already-revoked token revokes every active token of that user.
/// </summary>
public sealed class TokenService(
    IOptions<JwtOptions> options,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IIdentityService identity,
    TimeProvider clock) : ITokenService
{
    private readonly JwtOptions _jwt = options.Value;

    public async Task<TokenPair> IssueAsync(AuthUser user, CancellationToken cancellationToken)
    {
        var now = clock.UtcNowSeconds();
        var (pair, entity) = Create(user, now);
        refreshTokens.Add(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return pair;
    }

    public async Task<Result<RefreshOutcome>> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var now = clock.UtcNowSeconds();
        var stored = await refreshTokens.GetByHashAsync(Hash(refreshToken), cancellationToken);
        if (stored is null)
        {
            return Errors.RefreshTokenInvalid();
        }

        if (stored.IsRevoked)
        {
            // Reuse detection: a rotated or logged-out token came back, so assume theft and end every session.
            await RevokeAllActiveAsync(stored.UserId, now, cancellationToken);
            return Errors.RefreshTokenInvalid();
        }

        if (stored.IsExpired(now))
        {
            return Errors.RefreshTokenInvalid();
        }

        var user = await identity.FindByIdAsync(stored.UserId, cancellationToken);
        if (user is null)
        {
            return Errors.RefreshTokenInvalid();
        }

        var (pair, replacement) = Create(user, now);
        stored.Revoke(now, replacement.Id);
        refreshTokens.Add(replacement);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            // A parallel request already rotated this token; only one successor may exist.
            unitOfWork.DiscardChanges();
            return Errors.RefreshTokenInvalid();
        }

        return new RefreshOutcome(user, pair);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var stored = await refreshTokens.GetByHashAsync(Hash(refreshToken), cancellationToken);
        if (stored is null || stored.IsRevoked)
        {
            return;
        }

        stored.Revoke(clock.UtcNowSeconds());
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            unitOfWork.DiscardChanges(); // already revoked by a parallel request: the goal is met
        }
    }

    public Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken) =>
        RevokeAllActiveAsync(userId, clock.UtcNowSeconds(), cancellationToken);

    private async Task RevokeAllActiveAsync(Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        // Parallel reuse attempts may revoke the same rows; on a conflict reload and try again.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var active = await refreshTokens.GetActiveByUserAsync(userId, now, cancellationToken);
            if (active.Count == 0)
            {
                return;
            }

            foreach (var token in active)
            {
                token.Revoke(now);
            }

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (ConcurrencyConflictException)
            {
                unitOfWork.DiscardChanges();
            }
        }
    }

    public static string Hash(string rawToken) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    private (TokenPair Pair, RefreshToken Entity) Create(AuthUser user, DateTime now)
    {
        var accessExpires = now.AddMinutes(_jwt.AccessTokenMinutes);
        var refreshExpires = now.AddDays(_jwt.RefreshTokenDays);

        var rawRefresh = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));
        var entity = RefreshToken.Create(user.Id, Hash(rawRefresh), now, refreshExpires);

        return (new TokenPair(CreateAccessToken(user, now, accessExpires), accessExpires, rawRefresh, refreshExpires), entity);
    }

    private string CreateAccessToken(AuthUser user, DateTime now, DateTime expires)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim("name", user.FullName),
                new Claim("role", Roles.Owner),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            ]),
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(_jwt.KeyBytes), SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}
