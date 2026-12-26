namespace Mawid.Application.Dtos;

public sealed record RegisterRequest(string? Email, string? Password, string? FullName);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record RefreshRequest(string? RefreshToken);

public sealed record LogoutRequest(string? RefreshToken);

/// <param name="Language">Email language: <c>ar</c> (default) or <c>en</c>.</param>
public sealed record ForgotPasswordRequest(string? Email, string? Language = null);

public sealed record ResetPasswordRequest(string? Token, string? NewPassword);

public sealed record UserDto(Guid Id, string Email, string FullName);

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserDto User);

public sealed record BusinessSummaryDto(Guid Id, string Slug, string Name, bool IsActive);

public sealed record MeResponse(UserDto User, bool HasBusiness, BusinessSummaryDto? Business);
