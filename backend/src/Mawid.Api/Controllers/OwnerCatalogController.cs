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
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
public sealed class OwnerCatalogController(ICatalogService catalog) : ApiControllerBase
{
    [HttpGet("services")]
    [ProducesResponseType<IReadOnlyList<ServiceDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ServiceDto>>> List(CancellationToken cancellationToken) =>
        Respond(await catalog.ListAsync(cancellationToken));

    [HttpPost("services")]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ServiceDto>> Create([FromBody] UpsertServiceRequest request, CancellationToken cancellationToken)
    {
        var result = await catalog.CreateAsync(request, cancellationToken);
        return result.IsSuccess ? Created(result.Value) : Fail(result.Error!);
    }

    /// <summary>Updates a service; sending <c>isActive: true</c> reactivates an archived one.</summary>
    [HttpPut("services/{id:guid}")]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<ServiceDto>> Update(
        Guid id, [FromBody] UpsertServiceRequest request, CancellationToken cancellationToken) =>
        Respond(await catalog.UpdateAsync(id, request, cancellationToken));

    /// <summary>Archives the service (IsActive = false). Blocked while upcoming confirmed appointments use it.</summary>
    [HttpDelete("services/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult> Archive(Guid id, CancellationToken cancellationToken) =>
        RespondNoContent(await catalog.ArchiveAsync(id, cancellationToken));
}
