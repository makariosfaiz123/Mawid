using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Scheduling;
using Microsoft.Extensions.Logging;

namespace Mawid.Application.Services;

/// <summary>
/// Builds outbox emails (written in the same transaction as the business change) and performs the
/// best-effort side effects after commit: real-time pushes and the immediate outbox dispatch.
/// </summary>
public sealed class AppointmentNotifications(
    IEmailTemplateRenderer renderer,
    AppLinks links,
    IOutboxDispatcher dispatcher,
    IRealtimeNotifier notifier,
    TimeProvider clock,
    ILogger<AppointmentNotifications> logger)
{
    /// <summary>Returns null when the customer has no email address.</summary>
    public EmailOutboxMessage? BuildEmail(
        EmailKind kind,
        Appointment appointment,
        Business business,
        string staffName,
        string? manageToken,
        string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(appointment.CustomerEmail))
        {
            return null;
        }

        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var (date, time) = BusinessTime.ToLocal(appointment.StartUtc, zone);
        var manageUrl = manageToken is null
            ? null
            : links.ManageUrl(appointment.CustomerLanguage, business.Slug, appointment.Id, manageToken);

        var rendered = renderer.Render(new EmailTemplateModel(
            kind,
            appointment.CustomerLanguage,
            business.Name,
            business.Phone,
            business.Address,
            appointment.CustomerName,
            appointment.ServiceName,
            staffName,
            date.ToDateTime(time, DateTimeKind.Unspecified),
            appointment.DurationMinutes,
            appointment.Price,
            business.CancellationCutoffMinutes,
            manageUrl,
            links.RebookUrl(appointment.CustomerLanguage, business.Slug),
            reason));

        return EmailOutboxMessage.Create(
            appointment.Id,
            kind,
            appointment.CustomerEmail,
            appointment.CustomerName,
            rendered.Subject,
            rendered.HtmlBody,
            clock.UtcNowSeconds());
    }

    public Task AfterCreatedAsync(
        Business business, Appointment appointment, IReadOnlyCollection<Guid> outboxIds, CancellationToken cancellationToken) =>
        RunBestEffortAsync(
            "appointment created",
            async () =>
            {
                await PushSlotsChangedAsync(business, appointment, cancellationToken);
                await notifier.AppointmentCreatedAsync(business.Id, Payload(appointment), cancellationToken);
                await dispatcher.TryDispatchAsync(outboxIds, cancellationToken);
            });

    public Task AfterCancelledAsync(
        Business business, Appointment appointment, IReadOnlyCollection<Guid> outboxIds, CancellationToken cancellationToken) =>
        RunBestEffortAsync(
            "appointment cancelled",
            async () =>
            {
                await PushSlotsChangedAsync(business, appointment, cancellationToken);
                await notifier.AppointmentCancelledAsync(business.Id, Payload(appointment), cancellationToken);
                await dispatcher.TryDispatchAsync(outboxIds, cancellationToken);
            });

    public Task AfterUpdatedAsync(Business business, Appointment appointment, CancellationToken cancellationToken) =>
        RunBestEffortAsync(
            "appointment updated",
            () => notifier.AppointmentUpdatedAsync(business.Id, Payload(appointment), cancellationToken));

    public async Task SlotsChangedForDatesAsync(
        Business business, Guid staffId, IEnumerable<DateOnly> dates, CancellationToken cancellationToken)
    {
        await RunBestEffortAsync(
            "slots changed",
            async () =>
            {
                foreach (var date in dates)
                {
                    await notifier.SlotsChangedAsync(business.Slug, date, staffId, cancellationToken);
                }
            });
    }

    private Task PushSlotsChangedAsync(Business business, Appointment appointment, CancellationToken cancellationToken)
    {
        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var date = BusinessTime.LocalDateOf(appointment.StartUtc, zone);
        return notifier.SlotsChangedAsync(business.Slug, date, appointment.StaffId, cancellationToken);
    }

    private static AppointmentEventPayload Payload(Appointment a) =>
        new(a.Id, a.StartUtc, a.StaffId, a.Status.ToString());

    private async Task RunBestEffortAsync(string what, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Post-commit side effect failed ({What}); the request itself succeeded", what);
        }
    }
}
