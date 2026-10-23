using Mawid.Application.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace Mawid.Api.Realtime;

/// <summary>
/// Pushes events through SignalR. Best effort by contract: a failed push is logged and swallowed, because the
/// REST API is the source of truth and every client must work with REST alone.
/// </summary>
public sealed class SignalRRealtimeNotifier(
    IHubContext<PublicHub> publicHub,
    IHubContext<OwnerHub> ownerHub,
    ILogger<SignalRRealtimeNotifier> logger) : IRealtimeNotifier
{
    public Task SlotsChangedAsync(string slug, DateOnly localDate, Guid staffId, CancellationToken cancellationToken) =>
        SafeAsync(
            HubEvents.SlotsChanged,
            () => publicHub.Clients.Group(HubGroups.Business(slug)).SendAsync(
                HubEvents.SlotsChanged,
                new { date = localDate.ToString("yyyy-MM-dd"), staffId },
                cancellationToken));

    public Task AppointmentCreatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        ToOwnerAsync(HubEvents.AppointmentCreated, businessId, payload, cancellationToken);

    public Task AppointmentUpdatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        ToOwnerAsync(HubEvents.AppointmentUpdated, businessId, payload, cancellationToken);

    public Task AppointmentCancelledAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        ToOwnerAsync(HubEvents.AppointmentCancelled, businessId, payload, cancellationToken);

    private Task ToOwnerAsync(string method, Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        SafeAsync(method, () => ownerHub.Clients.Group(HubGroups.Owner(businessId)).SendAsync(method, payload, cancellationToken));

    private async Task SafeAsync(string eventName, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Real-time push {Event} failed; clients will pick the change up on their next refetch", eventName);
        }
    }
}
