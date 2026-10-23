using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;

namespace Mawid.Application.Common;

public static partial class ValidationExtensions
{
    /// <summary>Returns <c>null</c> when valid; otherwise a <c>validation_failed</c> error with camelCase field paths.</summary>
    public static Error? ToError(this ValidationResult result)
    {
        if (result.IsValid)
        {
            return null;
        }

        var errors = result.Errors
            .GroupBy(e => CamelCasePath(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
        return Errors.Validation(errors);
    }

    /// <summary>Validates and returns the error (if any) without throwing.</summary>
    public static Error? Check<T>(this IValidator<T> validator, T instance)
    {
        if (instance is null)
        {
            return Errors.Validation("body", "A request body is required.");
        }

        return validator.Validate(instance).ToError();
    }

    public static string CamelCasePath(string path) =>
        string.IsNullOrEmpty(path) ? "body" : SegmentStart().Replace(path, m => m.Value.ToLowerInvariant());

    [GeneratedRegex(@"(?<=^|\.)[A-Z]")]
    private static partial Regex SegmentStart();
}
