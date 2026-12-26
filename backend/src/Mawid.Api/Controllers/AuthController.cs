using Mawid.Api.Http;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Mawid.Api.Controllers;

[Route("api/v1/auth")]
[Tags("Auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IAuthService auth, IPasswordResetService passwordReset) : ApiControllerBase
{
    /// <summary>Creates an owner account and signs in.</summary>
    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.RegisterAsync(request, cancellationToken);
        return result.IsSuccess ? Created(result.Value) : Fail(result.Error!);
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked, ProblemFactory.ContentType)]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken) =>
        Respond(await auth.LoginAsync(request, cancellationToken));

    /// <summary>Rotates the refresh token. Presenting an already-used token revokes every session of the user.</summary>
    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimitPolicies.AuthRefresh)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshRequest request, CancellationToken cancellationToken) =>
        Respond(await auth.RefreshAsync(request, cancellationToken));

    [HttpPost("logout")]
    [EnableRateLimiting(RateLimitPolicies.AuthRefresh)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Logout([FromBody] LogoutRequest request, CancellationToken cancellationToken) =>
        RespondNoContent(await auth.LogoutAsync(request, cancellationToken));

    /// <summary>Emails a single-use reset link (60 minutes). Always 204, whether or not the account exists.</summary>
    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken) =>
        RespondNoContent(await passwordReset.RequestAsync(request, cancellationToken));

    /// <summary>Sets a new password with the token from the email and signs the user out everywhere.</summary>
    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken) =>
        RespondNoContent(await passwordReset.ResetAsync(request, cancellationToken));

    /// <summary>The signed-in user, whether they have created a business yet, and a business summary.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken cancellationToken) =>
        Respond(await auth.GetMeAsync(cancellationToken));
}
