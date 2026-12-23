using Mawid.IntegrationTests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Mawid.IntegrationTests.Api;

public sealed class HealthTests
{
    [Fact]
    public async Task Health_answers_200_without_touching_the_database()
    {
        // The connection string points at nothing and startup initialization is off: any DB call would hang or fail.
        await using var factory = await ApiFactory.CreateAsync(withDatabase: false);
        var client = factory.CreateApiClient();

        var result = await client.GetAsync("/health");

        result.Status.ShouldBe(200, result.ToString());
        result.Element.GetProperty("status").GetString().ShouldBe("ok");
        result.Element.GetProperty("version").GetString().ShouldNotBeNullOrEmpty();
        result.Element.GetProperty("timeUtc").GetDateTime().Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Ready_fails_with_a_problem_when_the_database_is_down()
    {
        await using var factory = await ApiFactory.CreateAsync(withDatabase: false);

        var result = await factory.CreateApiClient().GetAsync("/health/ready");

        result.Status.ShouldBe(503);
        result.ContentType.ShouldBe("application/problem+json");
        result.Code.ShouldBe("service_unavailable");
    }

    [Fact]
    public async Task Ready_succeeds_when_the_database_is_reachable()
    {
        await using var factory = await ApiFactory.CreateAsync();

        var result = await factory.CreateApiClient().GetAsync("/health/ready");

        result.Status.ShouldBe(200, result.ToString());
        result.Element.GetProperty("status").GetString().ShouldBe("ready");
    }

    [Fact]
    public async Task Responses_carry_the_security_headers()
    {
        await using var factory = await ApiFactory.CreateAsync(withDatabase: false);

        var result = await factory.CreateApiClient().GetAsync("/health");

        result.Header("X-Content-Type-Options").ShouldBe("nosniff");
        result.Header("Referrer-Policy").ShouldBe("no-referrer");
        result.Response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }
}

/// <summary>Google's OAuth consent screen links to these pages, so they must keep working without a database or login.</summary>
public sealed class SitePagesTests
{
    [Theory]
    [InlineData("/", "<h1>Mawid (", "href=\"/privacy\"")]
    [InlineData("/privacy", "<h1>Mawid privacy policy</h1>", "send-only permission")]
    public async Task Public_pages_are_html_and_need_no_database(string path, string heading, string content)
    {
        await using var factory = await ApiFactory.CreateAsync(withDatabase: false);
        var client = factory.CreateApiClient();

        var result = await client.GetAsync(path);
        var head = await client.SendAsync(HttpMethod.Head, path, null);

        result.Status.ShouldBe(200, result.ToString());
        result.ContentType.ShouldBe("text/html");
        result.Raw.ShouldContain(heading);
        result.Raw.ShouldContain(content);
        head.Status.ShouldBe(200);
    }
}

public sealed class ErrorFormatTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private ApiClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync();
        _client = _factory.CreateApiClient();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static void ShouldBeProblem(ApiResult result, int status, string code)
    {
        result.Status.ShouldBe(status, result.ToString());
        result.ContentType.ShouldBe("application/problem+json");
        var body = result.Element;
        body.GetProperty("status").GetInt32().ShouldBe(status);
        body.GetProperty("code").GetString().ShouldBe(code);
        body.GetProperty("title").GetString().ShouldNotBeNullOrEmpty();
        body.GetProperty("type").GetString().ShouldBe($"https://httpstatuses.com/{status}");
        body.GetProperty("traceId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Unknown_routes_are_not_found_problems()
    {
        ShouldBeProblem(await _client.GetAsync("/api/v1/nope"), 404, "not_found");
    }

    [Fact]
    public async Task Unknown_resources_are_not_found_problems()
    {
        ShouldBeProblem(await _client.GetAsync("/api/v1/public/businesses/does-not-exist"), 404, "not_found");
    }

    [Fact]
    public async Task Wrong_methods_are_problems()
    {
        ShouldBeProblem(await _client.PostAsync("/health", new { }), 405, "method_not_allowed");
    }

    [Fact]
    public async Task Missing_or_invalid_tokens_are_unauthorized_problems()
    {
        ShouldBeProblem(await _client.GetAsync("/api/v1/owner/business"), 401, "unauthorized");

        _client.AccessToken = "not-a-jwt";
        ShouldBeProblem(await _client.GetAsync("/api/v1/owner/business"), 401, "unauthorized");
    }

    [Fact]
    public async Task Validation_errors_list_camelCase_field_paths()
    {
        var result = await _client.PostAsync("/api/v1/auth/register", new { email = "nope", password = "short", fullName = "" });

        ShouldBeProblem(result, 400, "validation_failed");
        var errors = result.Element.GetProperty("errors");
        errors.GetProperty("email").GetArrayLength().ShouldBeGreaterThan(0);
        errors.GetProperty("password").GetArrayLength().ShouldBeGreaterThan(0);
        errors.GetProperty("fullName").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Malformed_json_and_bad_guids_are_validation_problems()
    {
        var malformed = await _client.SendAsync(HttpMethod.Post, "/api/v1/auth/login", "{ not json");
        ShouldBeProblem(malformed, 400, "validation_failed");

        var badGuid = await _client.GetAsync("/api/v1/public/appointments/not-a-guid");
        badGuid.Status.ShouldBe(404); // the {id:guid} route constraint does not match → unknown route
        badGuid.ContentType.ShouldBe("application/problem+json");

        var badQuery = await _client.GetAsync("/api/v1/public/businesses/some-biz/availability/slots?serviceId=zzz&date=2026-01-01");
        ShouldBeProblem(badQuery, 400, "validation_failed");
    }

    [Fact]
    public async Task A_missing_body_is_a_validation_problem()
    {
        var result = await _client.SendAsync(HttpMethod.Post, "/api/v1/auth/login", body: null);

        // No body also means no JSON content type, which MVC answers with 415.
        result.Status.ShouldBeOneOf(400, 415);
        result.ContentType.ShouldBe("application/problem+json");
        result.Code.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void The_request_body_limit_is_100_KB_in_both_Kestrel_and_IIS()
    {
        // TestServer does not enforce server limits, so assert the configuration that production servers receive.
        var kestrel = _factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;
        var iis = _factory.Services.GetRequiredService<IOptions<IISServerOptions>>().Value;

        kestrel.Limits.MaxRequestBodySize.ShouldBe(100 * 1024);
        iis.MaxRequestBodySize.ShouldBe(100 * 1024);
    }

    [Fact]
    public async Task Error_responses_never_leak_stack_traces()
    {
        var result = await _client.GetAsync("/api/v1/owner/business");

        result.Raw.ShouldNotContain("   at ");
        result.Raw.ShouldNotContain("Exception");
    }
}
