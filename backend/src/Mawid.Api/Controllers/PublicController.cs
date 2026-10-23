using Mawid.Api.Http;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Mawid.Api.Controllers;

/// <summary>Anonymous endpoints used by the public booking page and the guest manage page.</summary>
[Route("api/v1/public")]
[Tags("Public")]
public sealed class PublicController(
    IBusinessService businesses,
    IAvailabilityService availability,
    IBookingService booking) : ApiControllerBase
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotentReplayedHeader = "Idempotent-Replayed";
    public const string ManageTokenHeader = "X-Manage-Token";

    /// <summary>Business info, booking rules, active services and active staff.</summary>
    [HttpGet("businesses/{slug}")]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ProducesResponseType<PublicBusinessDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    public async Task<ActionResult<PublicBusinessDto>> GetBusiness(string slug, CancellationToken cancellationToken) =>
        Respond(await businesses.GetPublicAsync(slug, cancellationToken));

    /// <summary>Days (local dates) in the range that have at least one free slot.</summary>
    [HttpGet("businesses/{slug}/availability/days")]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ProducesResponseType<AvailabilityDaysDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<AvailabilityDaysDto>> GetDays(
        string slug,
        [FromQuery] Guid? serviceId,
        [FromQuery] Guid? staffId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (serviceId is null)
        {
            return Fail(Errors.Validation("serviceId", "The 'serviceId' is required."));
        }

        return Respond(await availability.GetDaysAsync(slug, serviceId.Value, staffId, from, to, cancellationToken));
    }

    /// <summary>Free start times for one local date.</summary>
    [HttpGet("businesses/{slug}/availability/slots")]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ProducesResponseType<AvailabilitySlotsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<AvailabilitySlotsDto>> GetSlots(
        string slug,
        [FromQuery] Guid? serviceId,
        [FromQuery] Guid? staffId,
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        if (serviceId is null)
        {
            return Fail(Errors.Validation("serviceId", "The 'serviceId' is required."));
        }

        return Respond(await availability.GetSlotsAsync(slug, serviceId.Value, staffId, date, cancellationToken));
    }

    /// <summary>
    /// Books an appointment. Send an <c>Idempotency-Key</c> (≤ 64 chars) so retries after a cold start are safe:
    /// a replay returns 200 with <c>Idempotent-Replayed: true</c>.
    /// </summary>
    [HttpPost("businesses/{slug}/appointments")]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<BookingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, ProblemFactory.ContentType)]
    public async Task<ActionResult<BookingResponse>> Book(
        string slug,
        [FromBody] CreateAppointmentRequest request,
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var result = await booking.CreatePublicAsync(slug, request, idempotencyKey, cancellationToken);
        if (result.IsFailure)
        {
            return Fail(result.Error!);
        }

        if (result.Value.Replayed)
        {
            Response.Headers[IdempotentReplayedHeader] = "true";
            return Ok(result.Value.Appointment);
        }

        return Created(result.Value.Appointment);
    }

    /// <summary>Appointment details for the guest holding the manage token.</summary>
    [HttpGet("appointments/{id:guid}")]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<PublicAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    public async Task<ActionResult<PublicAppointmentDto>> GetAppointment(
        Guid id,
        [FromHeader(Name = ManageTokenHeader)] string? manageToken,
        CancellationToken cancellationToken) =>
        Respond(await booking.GetPublicAsync(id, manageToken, cancellationToken));

    /// <summary>Cancels the appointment (idempotent) while before the cancellation cutoff.</summary>
    [HttpPost("appointments/{id:guid}/cancel")]
    [EnableRateLimiting(RateLimitPolicies.BookingWrite)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<PublicAppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, ProblemFactory.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, ProblemFactory.ContentType)]
    public async Task<ActionResult<PublicAppointmentDto>> Cancel(
        Guid id,
        [FromHeader(Name = ManageTokenHeader)] string? manageToken,
        CancellationToken cancellationToken) =>
        Respond(await booking.CancelPublicAsync(id, manageToken, cancellationToken));
}
