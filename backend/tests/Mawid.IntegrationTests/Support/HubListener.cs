using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Mawid.IntegrationTests.Support;

/// <summary>A SignalR client connected to the in-process test server that records every event it receives.</summary>
public sealed class HubListener : IAsyncDisposable
{
    private static readonly string[] AllEvents = ["SlotsChanged", "AppointmentCreated", "AppointmentUpdated", "AppointmentCancelled"];

    private readonly ConcurrentQueue<(string Event, JsonElement Payload)> _received = new();
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private HubListener(HubConnection connection)
    {
        Connection = connection;
        foreach (var name in AllEvents)
        {
            connection.On<JsonElement>(name, payload => _received.Enqueue((name, payload)));
        }

        connection.Closed += _ =>
        {
            _closed.TrySetResult();
            return Task.CompletedTask;
        };
    }

    public HubConnection Connection { get; }

    public IReadOnlyCollection<(string Event, JsonElement Payload)> Received => [.. _received];

    public static HubListener Create(
        ApiFactory factory, string pathAndQuery, string? accessToken = null, HttpTransportType transport = HttpTransportType.LongPolling)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, pathAndQuery), options =>
            {
                options.Transports = transport;
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.WebSocketFactory = async (context, cancellationToken) =>
                    await factory.Server.CreateWebSocketClient().ConnectAsync(context.Uri, cancellationToken);
                if (accessToken is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
        return new HubListener(connection);
    }

    public static async Task<HubListener> ConnectAsync(
        ApiFactory factory, string pathAndQuery, string? accessToken = null, HttpTransportType transport = HttpTransportType.LongPolling)
    {
        var listener = Create(factory, pathAndQuery, accessToken, transport);
        await listener.Connection.StartAsync();
        return listener;
    }

    public async Task<JsonElement> WaitForAsync(string eventName, int timeoutSeconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            var hit = _received.FirstOrDefault(e => e.Event == eventName);
            if (hit.Event is not null)
            {
                return hit.Payload;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(
            $"No '{eventName}' event within {timeoutSeconds}s. Received: [{string.Join(", ", _received.Select(e => e.Event))}]");
    }

    /// <summary>Asserts that no event of this name arrives within the (short) window.</summary>
    public async Task ShouldNotReceiveAsync(string eventName, int windowMilliseconds = 500)
    {
        await Task.Delay(windowMilliseconds);
        _received.Any(e => e.Event == eventName).ShouldBeFalse($"unexpected '{eventName}' event");
    }

    public async Task<bool> ClosedWithinAsync(int seconds = 10) =>
        await Task.WhenAny(_closed.Task, Task.Delay(TimeSpan.FromSeconds(seconds))) == _closed.Task;

    public async ValueTask DisposeAsync() => await Connection.DisposeAsync();
}
