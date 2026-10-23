using System.Text;

namespace Mawid.Infrastructure.Identity;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinKeyBytes = 32;

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "mawid-api";
    public string Audience { get; set; } = "mawid-web";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public byte[] KeyBytes => Encoding.UTF8.GetBytes(Key);

    /// <summary>Returns a description of every problem, or an empty list when valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (KeyBytes.Length < MinKeyBytes)
        {
            problems.Add($"Jwt:Key must be at least {MinKeyBytes} bytes.");
        }

        if (string.IsNullOrWhiteSpace(Issuer))
        {
            problems.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(Audience))
        {
            problems.Add("Jwt:Audience is required.");
        }

        if (AccessTokenMinutes <= 0)
        {
            problems.Add("Jwt:AccessTokenMinutes must be positive.");
        }

        if (RefreshTokenDays <= 0)
        {
            problems.Add("Jwt:RefreshTokenDays must be positive.");
        }

        return problems;
    }
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    /// <summary>HMAC key for guest manage links. Rotating it invalidates every outstanding link.</summary>
    public string ManageTokenKey { get; set; } = string.Empty;

    public byte[] ManageTokenKeyBytes => Encoding.UTF8.GetBytes(ManageTokenKey);
}
