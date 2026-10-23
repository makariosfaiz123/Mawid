using System.Security.Cryptography;
using System.Text;
using Mawid.Api.Http;
using Mawid.Application.Common;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;

namespace Mawid.Api.Controllers;

/// <summary>
/// Server-to-server endpoint called by the scheduled GitHub Actions workflow. Not for browsers: it is excluded from CORS
/// and is not rate limited. Auth is a shared secret compared in constant time.
/// </summary>
[Route("internal/jobs")]
[Tags("Ops")]
[AllowAnonymous]
[DisableCors]
public sealed class JobsController(IJobService jobs, IConfiguration configuration) : ApiControllerBase
{
    public const string JobKeyHeader = "X-Job-Key";

    /// <summary>
    /// Queues 24-hour reminders, flushes the email outbox (oldest first, retrying failures) and purges old rows.
    /// Idempotent and bounded to a 25 s budget; an overlapping run answers 409 <c>job_already_running</c>.
    /// </summary>
    [HttpPost("run")]
    [ProducesResponseType<JobRunResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    public async Task<ActionResult<JobRunResult>> Run(
        [FromHeader(Name = JobKeyHeader)] string? jobKey, CancellationToken cancellationToken)
    {
        if (!IsValidKey(jobKey))
        {
            return Fail(Errors.Unauthorized());
        }

        return Respond(await jobs.RunAsync(cancellationToken));
    }

    private bool IsValidKey(string? provided)
    {
        var expected = configuration["Jobs:Key"];
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        // Hash both sides first so the comparison is constant-time even when the lengths differ.
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
