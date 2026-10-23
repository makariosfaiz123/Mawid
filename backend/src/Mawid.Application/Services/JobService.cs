using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace Mawid.Application.Services;

public sealed record JobRunResult(
    int RemindersQueued,
    int EmailsSent,
    int EmailsFailed,
    int RefreshTokensPurged,
    int OutboxPurged,
    long DurationMs,
    bool BudgetExhausted);

/// <param name="Budget">Total time one run may take; every stage is bounded and stops early when it is spent.</param>
public sealed record JobOptions(TimeSpan Budget)
{
    public JobOptions()
        : this(TimeSpan.FromSeconds(25))
    {
    }
}

/// <summary>Process-wide guard so overlapping runs are rejected instead of doing the same work twice.</summary>
public sealed class JobRunLock
{
    public SemaphoreSlim Gate { get; } = new(1, 1);
}

public interface IJobService
{
    /// <summary>Queues reminders, flushes the email outbox and purges old rows. Safe to call any number of times.</summary>
    Task<Result<JobRunResult>> RunAsync(CancellationToken cancellationToken);
}

public sealed class JobService(
    IAppointmentRepository appointments,
    IBusinessRepository businesses,
    IOutboxRepository outbox,
    IRefreshTokenRepository refreshTokens,
    IOutboxDispatcher dispatcher,
    IUnitOfWork unitOfWork,
    IManageTokenService manageTokens,
    AppointmentNotifications notifications,
    JobRunLock runLock,
    JobOptions options,
    TimeProvider clock,
    ILogger<JobService> logger) : IJobService
{
    public const int ReminderBatchSize = 100;
    public const int OutboxBatchSize = 50;
    public const int PurgeBatchSize = 500;
    public static readonly TimeSpan PurgeAge = TimeSpan.FromDays(30);

    public async Task<Result<JobRunResult>> RunAsync(CancellationToken cancellationToken)
    {
        if (!await runLock.Gate.WaitAsync(0, cancellationToken))
        {
            return Errors.JobAlreadyRunning();
        }

        try
        {
            var started = clock.GetTimestamp();
            var budgetExhausted = false;
            bool OutOfBudget()
            {
                if (clock.GetElapsedTime(started) < options.Budget)
                {
                    return false;
                }

                budgetExhausted = true;
                return true;
            }

            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(options.Budget);

            var queued = await QueueRemindersAsync(OutOfBudget, cancellationToken);
            var (sent, failed) = await FlushOutboxAsync(OutOfBudget, budget.Token, cancellationToken);
            var (tokensPurged, outboxPurged) = await PurgeAsync(OutOfBudget, cancellationToken);

            var result = new JobRunResult(
                queued, sent, failed, tokensPurged, outboxPurged,
                (long)clock.GetElapsedTime(started).TotalMilliseconds, budgetExhausted);
            logger.LogInformation(
                "Job run finished: {Queued} reminders queued, {Sent} emails sent, {Failed} failed, {Tokens} tokens and {Outbox} outbox rows purged in {Ms} ms (budget exhausted: {Exhausted})",
                result.RemindersQueued, result.EmailsSent, result.EmailsFailed,
                result.RefreshTokensPurged, result.OutboxPurged, result.DurationMs, result.BudgetExhausted);
            return result;
        }
        finally
        {
            runLock.Gate.Release();
        }
    }

    /// <summary>
    /// Eligible: Confirmed, not yet queued, starting within the next 24 h, booked more than 24 h before the start,
    /// with an email address. Setting <c>ReminderQueuedAtUtc</c> and adding the outbox row happen in one save;
    /// the RowVersion check makes overlapping runs (for example on two instances) safe.
    /// </summary>
    private async Task<int> QueueRemindersAsync(Func<bool> outOfBudget, CancellationToken cancellationToken)
    {
        var queued = 0;
        while (!outOfBudget())
        {
            var now = clock.UtcNowSeconds();
            var batch = await appointments.GetReminderCandidatesAsync(now, ReminderBatchSize, cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }

            var owners = await businesses.GetByIdsAsync([.. batch.Select(a => a.BusinessId).Distinct()], cancellationToken);
            var added = 0;
            foreach (var appointment in batch)
            {
                if (!owners.TryGetValue(appointment.BusinessId, out var business))
                {
                    continue;
                }

                var message = notifications.BuildEmail(
                    EmailKind.Reminder,
                    appointment,
                    business,
                    appointment.Staff?.Name ?? string.Empty,
                    manageTokens.Create(appointment.Id));
                if (message is null)
                {
                    continue;
                }

                appointment.QueueReminder(now);
                outbox.Add(message);
                added++;
            }

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyConflictException)
            {
                // Another run took (some of) these appointments; leave the rest to the next run.
                unitOfWork.DiscardChanges();
                logger.LogInformation("Reminder batch skipped after a concurrency conflict");
                break;
            }

            queued += added;
            if (batch.Count < ReminderBatchSize || added == 0)
            {
                break;
            }
        }

        return queued;
    }

    private async Task<(int Sent, int Failed)> FlushOutboxAsync(
        Func<bool> outOfBudget, CancellationToken budgetToken, CancellationToken cancellationToken)
    {
        int sent = 0, failed = 0;
        while (!outOfBudget())
        {
            var result = await dispatcher.FlushPendingAsync(OutboxBatchSize, budgetToken);
            sent += result.Sent;
            failed += result.Failed;

            // Keep going only while whole batches succeed; a failing provider is not hammered within one run.
            if (result.Failed > 0 || result.Sent < OutboxBatchSize || cancellationToken.IsCancellationRequested)
            {
                break;
            }
        }

        return (sent, failed);
    }

    private async Task<(int Tokens, int Outbox)> PurgeAsync(Func<bool> outOfBudget, CancellationToken cancellationToken)
    {
        var cutoff = clock.UtcNowSeconds() - PurgeAge;
        int tokens = 0, rows = 0;

        while (!outOfBudget())
        {
            var deleted = await refreshTokens.PurgeAsync(cutoff, PurgeBatchSize, cancellationToken);
            tokens += deleted;
            if (deleted < PurgeBatchSize)
            {
                break;
            }
        }

        while (!outOfBudget())
        {
            var deleted = await outbox.PurgeSentBeforeAsync(cutoff, PurgeBatchSize, cancellationToken);
            rows += deleted;
            if (deleted < PurgeBatchSize)
            {
                break;
            }
        }

        return (tokens, rows);
    }
}
