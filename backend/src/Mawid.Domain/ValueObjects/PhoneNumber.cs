using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Mawid.Domain.ValueObjects;

/// <summary>An Egyptian mobile number in canonical form <c>+201XXXXXXXXX</c>.</summary>
public readonly partial record struct PhoneNumber
{
    private PhoneNumber(string value) => Value = value;

    public string Value { get; }

    public override string ToString() => Value;

    public static bool TryParse(string? input, [NotNullWhen(true)] out string? canonical)
    {
        canonical = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var cleaned = StripRegex().Replace(ToAsciiDigits(input), string.Empty);
        if (!ValidCharsRegex().IsMatch(cleaned))
        {
            return false;
        }

        string rest;
        if (cleaned.StartsWith("+20", StringComparison.Ordinal))
        {
            rest = cleaned[3..];
        }
        else if (cleaned.StartsWith("0020", StringComparison.Ordinal))
        {
            rest = cleaned[4..];
        }
        else if (cleaned.StartsWith("20", StringComparison.Ordinal))
        {
            rest = cleaned[2..];
        }
        else if (cleaned.StartsWith('0'))
        {
            rest = cleaned[1..];
        }
        else
        {
            return false;
        }

        if (!MobileRegex().IsMatch(rest))
        {
            return false;
        }

        canonical = "+20" + rest;
        return true;
    }

    public static PhoneNumber Parse(string input) =>
        TryParse(input, out var canonical)
            ? new PhoneNumber(canonical)
            : throw new FormatException("Not a valid Egyptian mobile number.");

    /// <summary>Arabic keyboards type Arabic-Indic (٠–٩) or Persian (۰–۹) digits.</summary>
    private static string ToAsciiDigits(string input) => string.Create(input.Length, input, static (span, source) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            span[i] = source[i] switch
            {
                >= '\u0660' and <= '\u0669' => (char)(source[i] - '\u0660' + '0'),
                >= '\u06F0' and <= '\u06F9' => (char)(source[i] - '\u06F0' + '0'),
                var other => other,
            };
        }
    });

    [GeneratedRegex(@"[\s\-()]")]
    private static partial Regex StripRegex();

    [GeneratedRegex(@"^\+?[0-9]+\z")]
    private static partial Regex ValidCharsRegex();

    [GeneratedRegex(@"^1[0125][0-9]{8}\z")]
    private static partial Regex MobileRegex();
}
