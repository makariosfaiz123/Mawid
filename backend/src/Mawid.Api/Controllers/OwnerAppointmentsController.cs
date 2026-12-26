using Mawid.Api.Http;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mawid.Api.Controllers;

[Route("api/v1/owner/appointments")]
[Authorize(Roles = Roles.Owner)]
[Tags("Owner")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, ProblemFactory.ContentType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, ProblemFactory.ContentType)]
public sealed class OwnerAppointmentsController(
    IOwnerAppointmentService appointments,
    IAvailabilityService availability,
    IBookingService booking) : ApiControllerBase
{
    /// <summary>Appointments for a local date range (≤ 92 days), sorted by start time.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<OwnerAppointmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<OwnerAppointmentDto>>> List(
        [FromQuery] OwnerAppointmentListQuery query, CancellationToken cancellationToken) =>
        Respond(await appointments.ListAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<OwnerAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    public async Task<ActionResult<OwnerAppointmentDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await appointments.GetAsync(id, cancellationToken));

    /// <summary>
    /// Free start times for a manual booking on one local date. Skips min-notice and max-advance, so earlier times of
    /// today are listed too.
    /// </summary>
    [HttpGet("slots")]
    [ProducesResponseType<AvailabilitySlotsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<AvailabilitySlotsDto>> Slots(
        [FromQuery] Guid? serviceId,
        [FromQuery] Guid? staffId,
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken) =>
        serviceId is null
            ? Fail(Errors.Validation("serviceId", "The 'serviceId' is required."))
            : Respond(await availability.GetOwnerSlotsAsync(serviceId.Value, staffId, date, cancellationToken));

    /// <summary>Manual (phone / walk-in) booking. Skips min-notice, max-advance and the per-phone limit.</summary>
    [HttpPost]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<BookingResponse>> CreateManual(
        [FromBody] CreateAppointmentRequest request,
        [FromHeader(Name = PublicController.IdempotencyKeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await booking.CreateManualAsync(request, idempotencyKey, cancellationToken);
        if (result.IsFailure)
        {
            return Fail(result.Error!);
        }

        if (result.Value.Replayed)
        {
            Response.Headers[PublicController.IdempotentReplayedHeader] = "true";
            return Ok(result.Value.Appointment);
        }

        return Created(result.Value.Appointment);
    }

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<OwnerAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<OwnerAppointmentDto>> Cancel(
        Guid id, [FromBody] CancelAppointmentRequest? request, CancellationToken cancellationToken) =>
        Respond(await appointments.CancelAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/complete")]
    [ProducesResponseType<OwnerAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<OwnerAppointmentDto>> Complete(
        Guid id, [FromBody] AppointmentActionRequest? request, CancellationToken cancellationToken) =>
        Respond(await appointments.CompleteAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/no-show")]
    [ProducesResponseType<OwnerAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<OwnerAppointmentDto>> NoShow(
        Guid id, [FromBody] AppointmentActionRequest? request, CancellationToken cancellationToken) =>
        Respond(await appointments.MarkNoShowAsync(id, request, cancellationToken));
}
