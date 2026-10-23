using Mawid.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Mawid.Api.Http;

[ApiController]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, ProblemFactory.ContentType)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, ProblemFactory.ContentType)]
public abstract class ApiControllerBase : ControllerBase
{
    protected ProblemResult Fail(Error error) => ProblemFactory.ToResult(HttpContext, error);

    protected ActionResult<T> Respond<T>(Result<T> result) =>
        result.IsSuccess ? Ok(result.Value) : Fail(result.Error!);

    protected ActionResult<T> Respond<T>(Result<T> result, Func<T, ActionResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : Fail(result.Error!);

    protected ActionResult RespondNoContent(Result result) =>
        result.IsSuccess ? NoContent() : Fail(result.Error!);

    protected ObjectResult Created<T>(T value) => StatusCode(StatusCodes.Status201Created, value);
}
