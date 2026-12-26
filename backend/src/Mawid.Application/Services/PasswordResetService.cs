using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Validation;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;

namespace Mawid.Application.Services;

/// <param name="ExcludedEmail">
/// The public demo account: its address is not a mailbox we own, so no reset link may ever be sent there.
/// </param>
public sealed record PasswordResetOptions(string? ExcludedEmail = null)
{
    /// <summary>How long a reset link works.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    /// <summary>At most one email per account in this period, whatever address the requests come from.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(2);
}

public interface IPasswordResetService
{
    /// <summary>Emails a reset link when the account exists. The answer is the same either way.</summary>
    Task<Result> RequestAsync(ForgotPasswordRequest request, CancellationToken cancellationToken);

    /// <summary>Sets the new password with a single-use token and ends every session of the user.</summary>
    Task<Result> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken);
}

public sealed class PasswordResetService(
    IIdentityService identity,
    ITokenService tokens,
    IOutboxRepository outbox,
    IOutboxDispatcher dispatcher,
    IEmailTemplateRenderer renderer,
    IUnitOfWork unitOfWork,
    AppLinks links,
    PasswordResetOptions options,
    TimeProvider clock) : IPasswordResetService
{
    private static readonly ForgotPasswordRequestValidator ForgotValidator = new();
    private static readonly ResetPasswordRequestValidator ResetValidator = new();

    public async Task<Result> RequestAsync(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        if (ForgotValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var ticket = await identity.CreatePasswordResetAsync(request.Email!.Trim(), cancellationToken);
        if (ticket is null || string.Equals(ticket.User.Email, options.ExcludedEmail, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Success();
        }

        var now = clock.UtcNowSeconds();
        if (await outbox.ExistsSinceAsync(
                EmailKind.PasswordReset, ticket.User.Email, now - PasswordResetOptions.Cooldown, cancellationToken))
        {
            return Result.Success();
        }

        var language = request.Language ?? "ar";
        var rendered = renderer.RenderPasswordReset(new PasswordResetEmailModel(
            language,
            ticket.User.FullName,
            links.PasswordResetUrl(language, ticket.Token),
            (int)PasswordResetOptions.Lifetime.TotalMinutes));
        var message = EmailOutboxMessage.Create(
            appointmentId: null,
            EmailKind.PasswordReset,
            ticket.User.Email,
            ticket.User.FullName,
            rendered.Subject,
            rendered.HtmlBody,
            now);
        outbox.Add(message);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await dispatcher.TryDispatchAsync([message.Id], cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (ResetValidator.Check(request) is { } invalid)
        {
            return invalid;
        }

        var user = await identity.ResetPasswordAsync(request.Token!, request.NewPassword!, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error!;
        }

        // The password has changed and the link is used up, so finish even if the client has gone away.
        await tokens.RevokeAllAsync(user.Value.Id, CancellationToken.None);
        return Result.Success();
    }
}
