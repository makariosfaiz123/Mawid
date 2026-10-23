using Mawid.Application.Abstractions;

namespace Mawid.Api.Realtime;

/// <summary>Placeholder until the SignalR notifier is wired in; real-time is an enhancement, never a dependency.</summary>
public sealed class NoOpRealtimeNotifier : IRealtimeNotifier
{
    public Task SlotsChangedAsync(string slug, DateOnly localDate, Guid staffId, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task AppointmentCreatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task AppointmentUpdatedAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task AppointmentCancelledAsync(Guid businessId, AppointmentEventPayload payload, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
