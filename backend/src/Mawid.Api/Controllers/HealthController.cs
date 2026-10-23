using System.Reflection;
using Mawid.Api.Http;
using Mawid.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Controllers;

public sealed record HealthResponse(string Status, string Version, DateTime TimeUtc);

[Route("health")]
[Tags("Ops")]
public sealed class HealthController(TimeProvider clock) : ApiControllerBase
{
    private static readonly string Version =
        typeof(HealthController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            .Split('+')[0] ?? "unknown";

    /// <summary>Liveness for keep-alive pings. Never touches the database.</summary>
    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Live() => new HealthResponse("ok", Version, clock.GetUtcNow().UtcDateTime);

    /// <summary>Readiness: checks database connectivity. Not for pinging — it wakes the database.</summary>
    [HttpGet("ready")]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, ProblemFactory.ContentType)]
    public async Task<ActionResult<HealthResponse>> Ready([FromServices] MawidDbContext db, CancellationToken cancellationToken)
    {
        var reachable = false;
        try
        {
            reachable = await db.Database.CanConnectAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // CanConnect reports false for most failures; anything else is also "not ready".
        }

        if (reachable)
        {
            return new HealthResponse("ready", Version, clock.GetUtcNow().UtcDateTime);
        }

        var problem = ProblemFactory.Create(
            HttpContext, StatusCodes.Status503ServiceUnavailable, "service_unavailable", "The database is not reachable.");
        return new ProblemResult(problem);
    }
}
