using Mawid.Application.Common;
using Mawid.Domain;
using Mawid.Domain.Entities;

namespace Mawid.Application.Abstractions;

public interface IEmailSender
{
    Task SendAsync(string to, string toName, string subject, string htmlBody, CancellationToken cancellationToken);
}

/// <param name="StartLocal">Business-local wall-clock start (Kind Unspecified).</param>
/// <param name="CancellationCutoffMinutes">Rendered as hours in the cancellation note.</param>
/// <param name="ManageUrl">Full guest link including the <c>#token=</c> fragment; null when not applicable.</param>
/// <param name="RebookUrl">Link to the public booking page.</param>
public sealed record EmailTemplateModel(
    EmailKind Kind,
    string Language,
    string BusinessName,
    string? BusinessPhone,
    string? BusinessAddress,
    string CustomerName,
    string ServiceName,
    string StaffName,
    DateTime StartLocal,
    int DurationMinutes,
    decimal Price,
    int CancellationCutoffMinutes,
    string? ManageUrl,
    string RebookUrl,
    string? Reason);

public sealed record RenderedEmail(string Subject, string HtmlBody);

public sealed record PasswordResetEmailModel(string Language, string FullName, string ResetUrl, int LifetimeMinutes);

public interface IEmailTemplateRenderer
{
    RenderedEmail Render(EmailTemplateModel model);

    RenderedEmail RenderPasswordReset(PasswordResetEmailModel model);
}

/// <summary>Sends sent-immediately outbox messages and flushes pending ones. Never throws for send failures.</summary>
public interface IOutboxDispatcher
{
    /// <summary>Best effort within a 5 s budget; failures stay in the outbox for the next job run.</summary>
    Task TryDispatchAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken);

    /// <summary>Sends up to <paramref name="batchSize"/> pending messages (oldest first).</summary>
    Task<OutboxFlushResult> FlushPendingAsync(int batchSize, CancellationToken cancellationToken);
}

public sealed record OutboxFlushResult(int Sent, int Failed);

public sealed record AppointmentEventPayload(Guid Id, DateTime StartUtc, Guid StaffId, string Status);

/// <summary>Real-time push. Every call is best effort: implementations must not throw.</summary>
public interface IRealtimeNotifier
{
    Task SlotsChangedAsync(string slug, DateOnly localDate, Guid staffId, CancellationToken cancellationToken);

    Task AppointmentCreatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken);

    Task AppointmentUpdatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken);

    Task AppointmentCancelledAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken);
}

public sealed record AuthUser(Guid Id, string Email, string FullName);

/// <param name="Token">Opaque: identifies the user and proves the request. Only ever sent to the account's own address.</param>
public sealed record PasswordResetTicket(AuthUser User, string Token);

public interface IIdentityService
{
    Task<Result<AuthUser>> RegisterAsync(
        string email, string password, string fullName, CancellationToken cancellationToken);

    /// <summary>Checks the password and applies the lockout policy (5 failures → 5 minutes).</summary>
    Task<Result<AuthUser>> ValidateCredentialsAsync(
        string email, string password, CancellationToken cancellationToken);

    Task<AuthUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Null when no account uses this email.</summary>
    Task<PasswordResetTicket?> CreatePasswordResetAsync(string email, CancellationToken cancellationToken);

    /// <summary>Sets the password and lifts a lockout. Unknown, expired and used tokens all give the same error.</summary>
    Task<Result<AuthUser>> ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken);
}

public sealed record TokenPair(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc);

public sealed record RefreshOutcome(AuthUser User, TokenPair Tokens);

public interface ITokenService
{
    Task<TokenPair> IssueAsync(AuthUser user, CancellationToken cancellationToken);

    /// <summary>Rotates the refresh token; presenting a revoked one revokes every token of the user.</summary>
    Task<Result<RefreshOutcome>> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes the presented token. Unknown tokens are ignored.</summary>
    Task RevokeAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes every active refresh token of the user.</summary>
    Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken);
}

public interface IManageTokenService
{
    string Create(Guid appointmentId);

    bool Verify(Guid appointmentId, string? token);
}

public interface ICurrentUser
{
    Guid? UserId { get; }
}

public interface ICurrentBusinessAccessor
{
    /// <summary>The signed-in owner's business, or <c>forbidden</c> when none was created yet. Cached per scope.</summary>
    Task<Result<Business>> GetBusinessAsync(CancellationToken cancellationToken);
}

/// <summary>Builds links that appear in emails.</summary>
public sealed record AppLinks(string PublicWebBaseUrl)
{
    public string ManageUrl(string language, string slug, Guid appointmentId, string manageToken) =>
        $"{PublicWebBaseUrl.TrimEnd('/')}/{language}/b/{slug}/manage/{appointmentId}#token={manageToken}";

    public string PasswordResetUrl(string language, string token) =>
        $"{PublicWebBaseUrl.TrimEnd('/')}/{language}/reset-password#token={token}";

    public string RebookUrl(string language, string slug) =>
        $"{PublicWebBaseUrl.TrimEnd('/')}/{language}/b/{slug}";
}
