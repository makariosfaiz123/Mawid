using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mawid.IntegrationTests.Support;

namespace Mawid.IntegrationTests.Api;

/// <summary>
/// Generates <c>docs/openapi.json</c>, the contract the frontend client is generated from. The file is rewritten on
/// every run; CI runs the tests and then <c>git diff --exit-code docs/openapi.json</c>, so a stale committed file
/// fails the build. No database is needed to describe the API.
/// </summary>
public sealed class OpenApiExportTests
{
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static async Task<string> GenerateAsync()
    {
        await using var factory = await ApiFactory.CreateAsync(withDatabase: false);
        var response = await factory.CreateApiClient().GetAsync("/openapi/v1.json");
        response.Status.ShouldBe(200, response.ToString());

        var document = JsonNode.Parse(response.Raw)!;
        return document.ToJsonString(Pretty).ReplaceLineEndings("\n") + "\n";
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "Mawid.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Could not find the repository root (backend/Mawid.sln).");
    }

    [Fact]
    public async Task The_document_is_deterministic_and_exported_to_docs_openapi_json()
    {
        var first = await GenerateAsync();
        var second = await GenerateAsync();
        second.ShouldBe(first, "the OpenAPI document must not depend on the host or the run");

        var path = Environment.GetEnvironmentVariable("MAWID_OPENAPI_OUT") ?? Path.Combine(RepoRoot(), "docs", "openapi.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, first, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    [Fact]
    public async Task The_document_describes_every_endpoint_the_spec_lists()
    {
        var document = JsonNode.Parse(await GenerateAsync())!;
        var paths = document["paths"]!.AsObject();
        var operations = paths
            .SelectMany(p => p.Value!.AsObject().Select(o => $"{o.Key.ToUpperInvariant()} {p.Key}"))
            .ToHashSet();

        string[] expected =
        [
            "GET /health", "GET /health/ready", "POST /internal/jobs/run",
            "GET /api/v1/public/businesses/{slug}",
            "GET /api/v1/public/businesses/{slug}/availability/days",
            "GET /api/v1/public/businesses/{slug}/availability/slots",
            "POST /api/v1/public/businesses/{slug}/appointments",
            "GET /api/v1/public/appointments/{id}",
            "POST /api/v1/public/appointments/{id}/cancel",
            "POST /api/v1/auth/register", "POST /api/v1/auth/login", "POST /api/v1/auth/refresh",
            "POST /api/v1/auth/logout", "GET /api/v1/auth/me",
            "POST /api/v1/auth/forgot-password", "POST /api/v1/auth/reset-password",
            "POST /api/v1/owner/business", "GET /api/v1/owner/business", "PUT /api/v1/owner/business",
            "GET /api/v1/owner/services", "POST /api/v1/owner/services",
            "PUT /api/v1/owner/services/{id}", "DELETE /api/v1/owner/services/{id}",
            "GET /api/v1/owner/staff", "POST /api/v1/owner/staff",
            "PUT /api/v1/owner/staff/{id}", "DELETE /api/v1/owner/staff/{id}",
            "PUT /api/v1/owner/staff/{id}/services",
            "GET /api/v1/owner/staff/{id}/working-hours", "PUT /api/v1/owner/staff/{id}/working-hours",
            "GET /api/v1/owner/staff/{id}/time-off", "POST /api/v1/owner/staff/{id}/time-off",
            "DELETE /api/v1/owner/time-off/{id}",
            "GET /api/v1/owner/appointments", "GET /api/v1/owner/appointments/{id}", "POST /api/v1/owner/appointments",
            "POST /api/v1/owner/appointments/{id}/cancel", "POST /api/v1/owner/appointments/{id}/complete",
            "POST /api/v1/owner/appointments/{id}/no-show",
            "GET /api/v1/owner/dashboard/summary",
        ];

        expected.Where(e => !operations.Contains(e)).ShouldBeEmpty("endpoints missing from the OpenAPI document");
    }

    [Fact]
    public async Task The_document_has_bearer_auth_no_host_specific_servers_and_problem_responses()
    {
        var document = JsonNode.Parse(await GenerateAsync())!;

        document["info"]!["title"]!.GetValue<string>().ShouldBe("Mawid API");
        document["servers"].ShouldBeNull();
        document["components"]!["securitySchemes"]!["Bearer"]!["scheme"]!.GetValue<string>().ShouldBe("bearer");

        var ownerOperation = document["paths"]!["/api/v1/owner/business"]!["get"]!;
        ownerOperation["security"].ShouldNotBeNull();
        document["paths"]!["/api/v1/public/businesses/{slug}"]!["get"]!["security"].ShouldBeNull();

        var conflict = document["paths"]!["/api/v1/public/businesses/{slug}/appointments"]!["post"]!["responses"]!["409"]!;
        conflict["content"]!.AsObject().ContainsKey("application/problem+json").ShouldBeTrue();
    }
}
