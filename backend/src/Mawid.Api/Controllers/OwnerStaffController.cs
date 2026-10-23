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
public sealed class OwnerStaffController(IStaffManagementService staff) : ApiControllerBase
{
    [HttpGet("staff")]
    [ProducesResponseType<IReadOnlyList<StaffDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StaffDto>>> List(CancellationToken cancellationToken) =>
        Respond(await staff.ListAsync(cancellationToken));

    [HttpPost("staff")]
    [ProducesResponseType<StaffDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<StaffDto>> Create([FromBody] UpsertStaffRequest request, CancellationToken cancellationToken)
    {
        var result = await staff.CreateAsync(request, cancellationToken);
        return result.IsSuccess ? Created(result.Value) : Fail(result.Error!);
    }

    [HttpPut("staff/{id:guid}")]
    [ProducesResponseType<StaffDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<StaffDto>> Update(
        Guid id, [FromBody] UpsertStaffRequest request, CancellationToken cancellationToken) =>
        Respond(await staff.UpdateAsync(id, request, cancellationToken));

    /// <summary>Archives the staff member. Blocked while upcoming confirmed appointments are assigned.</summary>
    [HttpDelete("staff/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult> Archive(Guid id, CancellationToken cancellationToken) =>
        RespondNoContent(await staff.ArchiveAsync(id, cancellationToken));

    /// <summary>Replaces the set of services the staff member offers.</summary>
    [HttpPut("staff/{id:guid}/services")]
    [ProducesResponseType<StaffDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<StaffDto>> SetServices(
        Guid id, [FromBody] SetStaffServicesRequest request, CancellationToken cancellationToken) =>
        Respond(await staff.SetServicesAsync(id, request, cancellationToken));

    [HttpGet("staff/{id:guid}/working-hours")]
    [ProducesResponseType<WorkingHoursDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WorkingHoursDto>> GetWorkingHours(Guid id, CancellationToken cancellationToken) =>
        Respond(await staff.GetWorkingHoursAsync(id, cancellationToken));

    /// <summary>Replaces every working interval. A day without intervals is a day off; breaks are two intervals.</summary>
    [HttpPut("staff/{id:guid}/working-hours")]
    [ProducesResponseType<WorkingHoursDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WorkingHoursDto>> ReplaceWorkingHours(
        Guid id, [FromBody] ReplaceWorkingHoursRequest request, CancellationToken cancellationToken) =>
        Respond(await staff.ReplaceWorkingHoursAsync(id, request, cancellationToken));

    [HttpGet("staff/{id:guid}/time-off")]
    [ProducesResponseType<IReadOnlyList<TimeOffDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TimeOffDto>>> ListTimeOff(Guid id, CancellationToken cancellationToken) =>
        Respond(await staff.ListTimeOffAsync(id, cancellationToken));

    /// <summary>Adds a whole-day time-off range. Existing appointments are reported, never cancelled automatically.</summary>
    [HttpPost("staff/{id:guid}/time-off")]
    [ProducesResponseType<TimeOffCreatedDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TimeOffCreatedDto>> AddTimeOff(
        Guid id, [FromBody] CreateTimeOffRequest request, CancellationToken cancellationToken)
    {
        var result = await staff.AddTimeOffAsync(id, request, cancellationToken);
        return result.IsSuccess ? Created(result.Value) : Fail(result.Error!);
    }

    [HttpDelete("time-off/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> DeleteTimeOff(Guid id, CancellationToken cancellationToken) =>
        RespondNoContent(await staff.DeleteTimeOffAsync(id, cancellationToken));
}
