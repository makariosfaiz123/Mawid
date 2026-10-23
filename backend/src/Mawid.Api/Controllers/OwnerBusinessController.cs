using Mawid.Api.Http;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mawid.Api.Controllers;

[Route("api/v1/owner")]
[Authorize(Roles = Roles.Owner)]
[Tags("Owner")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, ProblemFactory.ContentType)]
public sealed class OwnerBusinessController(IBusinessService businesses, IDashboardService dashboard) : ApiControllerBase
{
    /// <summary>Creates the owner's one business. Slug and time zone cannot be changed later.</summary>
    [HttpPost("business")]
    [ProducesResponseType<BusinessDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    public async Task<ActionResult<BusinessDto>> Create([FromBody] CreateBusinessRequest request, CancellationToken cancellationToken)
    {
        var result = await businesses.CreateAsync(request, cancellationToken);
        return result.IsSuccess ? Created(result.Value) : Fail(result.Error!);
    }

    [HttpGet("business")]
    [ProducesResponseType<BusinessDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BusinessDto>> Get(CancellationToken cancellationToken) =>
        Respond(await businesses.GetOwnAsync(cancellationToken));

    [HttpPut("business")]
    [ProducesResponseType<BusinessDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BusinessDto>> Update([FromBody] UpdateBusinessRequest request, CancellationToken cancellationToken) =>
        Respond(await businesses.UpdateAsync(request, cancellationToken));

    /// <summary>Appointment counts, completed revenue and breakdowns for a local date range (default: this month).</summary>
    [HttpGet("dashboard/summary")]
    [ProducesResponseType<DashboardSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardSummaryDto>> Summary(
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        Respond(await dashboard.GetSummaryAsync(from, to, cancellationToken));
}
