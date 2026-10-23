using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain.Repositories;

namespace Mawid.Application.Services;

public interface IAuthService
{
    Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<Result<AuthResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken);

    Task<Result> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken);

    Task<Result<MeResponse>> GetMeAsync(CancellationToken cancellationToken);
}

public sealed class AuthService(
    IIdentityService identity,
    ITokenService tokens,
    IBusinessRepository businesses,
    ICurrentUser currentUser) : IAuthService
{
    private static readonly RegisterRequestValidator RegisterValidator = new();
    private static readonly LoginRequestValidator LoginValidator = new();
    private static readonly RefreshTokenRequestValidator RefreshValidator = new();
    private static readonly LogoutRequestValidator LogoutValidator = new();

    public async Task<Result<AuthResponse>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (RegisterValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var user = await identity.RegisterAsync(
            request.Email!.Trim(), request.Password!, request.FullName!.Trim(), cancellationToken);
        return user.IsFailure ? user.Error! : await IssueAsync(user.Value, cancellationToken);
    }

    public async Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        if (LoginValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var user = await identity.ValidateCredentialsAsync(request.Email!.Trim(), request.Password!, cancellationToken);
        return user.IsFailure ? user.Error! : await IssueAsync(user.Value, cancellationToken);
    }

    public async Task<Result<AuthResponse>> RefreshAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        if (RefreshValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var outcome = await tokens.RefreshAsync(request.RefreshToken!, cancellationToken);
        return outcome.IsFailure ? outcome.Error! : ToResponse(outcome.Value.User, outcome.Value.Tokens);
    }

    public async Task<Result> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken)
    {
        if (LogoutValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        await tokens.RevokeAsync(request.RefreshToken!, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<MeResponse>> GetMeAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Errors.Unauthorized();
        }

        var user = await identity.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Errors.Unauthorized();
        }

        var business = await businesses.GetByOwnerAsync(userId, cancellationToken);
        return new MeResponse(
            new UserDto(user.Id, user.Email, user.FullName),
            business is not null,
            business is null ? null : new BusinessSummaryDto(business.Id, business.Slug, business.Name, business.IsActive));
    }

    private async Task<AuthResponse> IssueAsync(AuthUser user, CancellationToken cancellationToken) =>
        ToResponse(user, await tokens.IssueAsync(user, cancellationToken));

    private static AuthResponse ToResponse(AuthUser user, TokenPair pair) => new(
        pair.AccessToken,
        pair.AccessTokenExpiresAtUtc,
        pair.RefreshToken,
        pair.RefreshTokenExpiresAtUtc,
        new UserDto(user.Id, user.Email, user.FullName));
}
