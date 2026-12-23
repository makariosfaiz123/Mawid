using System.Text;
using Mawid.Infrastructure.Identity;

namespace Mawid.Api.Configuration;

/// <summary>Fails fast at startup, with every problem listed, instead of failing on the first request.</summary>
public static class StartupConfigValidator
{
    private const int MinSecretBytes = 32;

    public static void Validate(IConfiguration configuration)
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
        {
            problems.Add("ConnectionStrings:Default is required.");
        }

        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        problems.AddRange(jwt.Validate());

        RequireSecret(configuration, "Security:ManageTokenKey", problems);
        RequireSecret(configuration, "Jobs:Key", problems);

        var webBase = configuration["App:PublicWebBaseUrl"];
        if (!Uri.TryCreate(webBase, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            problems.Add("App:PublicWebBaseUrl must be an absolute http(s) URL.");
        }

        var provider = configuration["Email:Provider"] ?? "Fake";
        if (provider.Equals("Brevo", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(configuration["Brevo:ApiKey"]))
            {
                problems.Add("Brevo:ApiKey is required when Email:Provider=Brevo.");
            }

            if (string.IsNullOrWhiteSpace(configuration["Brevo:SenderEmail"]))
            {
                problems.Add("Brevo:SenderEmail is required when Email:Provider=Brevo.");
            }
        }
        else if (provider.Equals("Gmail", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var key in new[] { "ClientId", "ClientSecret", "RefreshToken", "SenderEmail" })
            {
                if (string.IsNullOrWhiteSpace(configuration[$"Gmail:{key}"]))
                {
                    problems.Add($"Gmail:{key} is required when Email:Provider=Gmail.");
                }
            }
        }
        else if (!provider.Equals("Fake", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"Email:Provider must be 'Brevo', 'Gmail' or 'Fake' (was '{provider}').");
        }

        foreach (var origin in configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var o) || o.AbsolutePath != "/")
            {
                problems.Add($"Cors:AllowedOrigins contains an invalid origin '{origin}' (use scheme://host[:port], no path).");
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                "Invalid configuration:" + Environment.NewLine + " - " + string.Join(Environment.NewLine + " - ", problems));
        }
    }

    private static void RequireSecret(IConfiguration configuration, string key, List<string> problems)
    {
        var value = configuration[key];
        if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) < MinSecretBytes)
        {
            problems.Add($"{key} is required and must be at least {MinSecretBytes} bytes.");
        }
    }
}
