using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.SignalR;

namespace Day0Api;

public sealed class EchoHub : Hub
{
    /// <summary>Echoes the message and reports the transport the server sees for this connection.</summary>
    public object Echo(string message) => new
    {
        message,
        transport = Context.Features.Get<IHttpTransportFeature>()?.TransportType.ToString() ?? "unknown",
        connectionId = Context.ConnectionId,
        serverTimeUtc = DateTime.UtcNow,
    };
}
