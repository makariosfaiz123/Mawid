using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;


namespace Mawid.Api.Http;

public static class ExceptionHandling
{
    /// <summary>Unhandled exceptions → problem+json 500 (no stack trace outside Development); bad requests → 400/413.</summary>
    public static async Task HandleAsync(HttpContext context)
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Mawid.Api.Errors");

        ProblemDetails problem;
        if (exception is BadHttpRequestException bad)
        {
            problem = bad.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? ProblemFactory.Create(context, 413, "payload_too_large", "The request body is too large.")
                : ProblemFactory.Create(context, 400, "validation_failed", "The request could not be read.");
            logger.LogInformation("Rejected request: {Reason}", bad.Message);
        }
        else
        {
            var development = context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment();
            problem = ProblemFactory.Create(
                context,
                StatusCodes.Status500InternalServerError,
                "internal_error",
                "An unexpected error occurred.",
                development ? exception?.Message : null);
            logger.LogError(exception, "Unhandled exception");
        }

        await ProblemFactory.WriteAsync(context, problem);
    }

    /// <summary>Gives body-less error responses (unknown route, wrong method, bad media type) a problem+json body.</summary>
    public static Task WriteStatusCodeProblemAsync(StatusCodeContext context)
    {
        var http = context.HttpContext;
        var status = http.Response.StatusCode;
        var (code, title) = status switch
        {
            StatusCodes.Status404NotFound => ("not_found", "The requested resource was not found."),
            StatusCodes.Status405MethodNotAllowed => ("method_not_allowed", "The HTTP method is not allowed for this resource."),
            StatusCodes.Status415UnsupportedMediaType => ("unsupported_media_type", "The request content type is not supported; use application/json."),
            StatusCodes.Status401Unauthorized => ("unauthorized", "Authentication is required."),
            StatusCodes.Status403Forbidden => ("forbidden", "Access is forbidden."),
            >= 500 => ("internal_error", "An unexpected error occurred."),
            _ => ("validation_failed", "The request could not be processed."),
        };

        return ProblemFactory.WriteAsync(http, ProblemFactory.Create(http, status, code, title));
    }

    /// <summary>Maps MVC model-binding failures (bad GUIDs, malformed JSON, …) to <c>validation_failed</c>.</summary>
    public static IActionResult InvalidModelState(ActionContext context)
    {
        var errors = context.ModelState
            .Where(entry => entry.Value is { Errors.Count: > 0 })
            .GroupBy(entry => FieldName(entry.Key))
            .ToDictionary(
                g => g.Key,
                g => g.SelectMany(e => e.Value!.Errors)
                    .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "The value is invalid." : e.ErrorMessage)
                    .Distinct()
                    .ToArray());

        var problem = ProblemFactory.Create(
            context.HttpContext,
            StatusCodes.Status400BadRequest,
            "validation_failed",
            "One or more validation errors occurred.",
            errors: errors);
        return new ProblemResult(problem);
    }

    private static string FieldName(string key)
    {
        var name = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        name = name == "$" ? string.Empty : name;
        if (name.Length == 0)
        {
            return "body";
        }

        return string.Join('.', name.Split('.').Select(segment => segment.Length == 0 ? segment : char.ToLowerInvariant(segment[0]) + segment[1..]));
    }
}
