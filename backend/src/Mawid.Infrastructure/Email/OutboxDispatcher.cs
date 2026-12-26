using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Services;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Email;

/// <summary>
/// Sends outbox rows. Immediate dispatch after a booking is best effort within a 5 s budget; whatever is left
/// is retried (up to <see cref="EmailOutboxMessage.MaxAttempts"/> times) by the jobs endpoint.
/// </summary>
public sealed class OutboxDispatcher(
    IOutboxRepository outbox,
    IAppointmentRepository appointments,
    IUnitOfWork unitOfWork,
    IEmailSender sender,
    TimeProvider clock,
    ILogger<OutboxDispatcher> logger) : IOutboxDispatcher
{
    public static readonly TimeSpan ImmediateBudget = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PerMessageTimeout = TimeSpan.FromSeconds(10);

    public async Task TryDispatchAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken)
    {
        if (messageIds.Count == 0)
        {
            return;
        }

        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(ImmediateBudget);

            foreach (var message in await outbox.GetByIdsAsync(messageIds, budget.Token))
            {
                if (message.SentAtUtc is not null)
                {
                    continue;
                }

                if (await SendOneAsync(message, budget.Token) == SendOutcome.OutOfBudget)
                {
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            // The booking is already committed; the job run will pick the message up.
            logger.LogWarning(ex, "Immediate email dispatch failed; messages stay in the outbox");
        }
    }

    public async Task<OutboxFlushResult> FlushPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        int sent = 0, failed = 0;
        foreach (var message in await outbox.GetPendingAsync(batchSize, EmailOutboxMessage.MaxAttempts, cancellationToken))
        {
            switch (await SendOneAsync(message, cancellationToken))
            {
                case SendOutcome.Sent:
                    sent++;
                    break;
                case SendOutcome.Failed:
                    failed++;
                    break;
                case SendOutcome.OutOfBudget:
                    return new OutboxFlushResult(sent, failed);
            }
        }

        return new OutboxFlushResult(sent, failed);
    }

    private async Task<SendOutcome> SendOneAsync(EmailOutboxMessage message, CancellationToken cancellationToken)
    {
        if (message.Kind == EmailKind.Reminder && message.AppointmentId is { } appointmentId
            && !await IsStillConfirmedAsync(appointmentId, cancellationToken))
        {
            // The appointment was cancelled or finished since the reminder was queued: nothing to remind about.
            message.MarkSent(clock.UtcNowSeconds());
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            return SendOutcome.Skipped;
        }

        if (message.Kind == EmailKind.PasswordReset
            && clock.GetUtcNow().UtcDateTime >= message.CreatedAtUtc + PasswordResetOptions.Lifetime)
        {
            // The link inside has expired; a late email would only confuse the owner.
            message.MarkSent(clock.UtcNowSeconds());
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            return SendOutcome.Skipped;
        }

        try
        {
            using var perMessage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            perMessage.CancelAfter(PerMessageTimeout);
            await sender.SendAsync(message.ToEmail, message.ToName, message.Subject, message.HtmlBody, perMessage.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return SendOutcome.OutOfBudget; // the caller's budget ended; this is not the message's fault
        }
        catch (Exception ex)
        {
            message.RecordFailure($"{ex.GetType().Name}: {ex.Message}");
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            logger.LogWarning(
                "Email {MessageId} to {To} failed (attempt {Attempts}): {Error}",
                message.Id, LogMask.Email(message.ToEmail), message.Attempts, ex.GetType().Name);
            return SendOutcome.Failed;
        }

        message.MarkSent(clock.UtcNowSeconds());
        await unitOfWork.SaveChangesAsync(CancellationToken.None); // record the success even if the caller was cancelled
        return SendOutcome.Sent;
    }

    private async Task<bool> IsStillConfirmedAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await appointments.GetByIdAsync(appointmentId, cancellationToken);
        return appointment is { Status: AppointmentStatus.Confirmed };
    }

    private enum SendOutcome
    {
        Sent,
        Failed,
        Skipped,
        OutOfBudget,
    }
}
