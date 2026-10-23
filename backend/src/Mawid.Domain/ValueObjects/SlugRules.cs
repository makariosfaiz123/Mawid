using System.Text.RegularExpressions;

namespace Mawid.Domain.ValueObjects;

public static partial class SlugRules
{
    public const int MinLength = 3;
    public const int MaxLength = 40;

    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
    {
        "api", "admin", "b", "auth", "www", "app", "login", "register",
        "dashboard", "health", "hubs", "internal", "static",
    };

    /// <summary>Format check only: lowercase letters, digits and single hyphens, 3–40 chars.</summary>
    public static bool IsValidFormat(string? slug) =>
        slug is { Length: >= MinLength and <= MaxLength } && SlugRegex().IsMatch(slug);

    public static bool IsReserved(string slug) => Reserved.Contains(slug);

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugRegex();
}
