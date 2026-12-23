using Mawid.IntegrationTests.Support;

namespace Mawid.IntegrationTests.Api;

public sealed class RateLimitingTests
{
    private static Task<ApiFactory> TinyLimitsAsync(bool trustForwardedHeaders = false) => ApiFactory.CreateAsync(c =>
    {
        if (trustForwardedHeaders)
        {
            c["Features:TrustForwardedHeaders"] = "true";
        }

        c["RateLimiting:Enabled"] = "true";
        c["RateLimiting:BookingWritePermits"] = "3";
        c["RateLimiting:BookingWriteWindowMinutes"] = "10";
        c["RateLimiting:PublicReadPerMinute"] = "4";
        c["RateLimiting:AuthPerMinute"] = "3";
        c["RateLimiting:RefreshPerMinute"] = "3";
    }, start: ApiFactory.SundayMorning);

    [Fact]
    public async Task Exceeding_booking_write_returns_429_with_Retry_After()
    {
        await using var factory = await TinyLimitsAsync();
        var salon = await Scenario.CreateSalonAsync(factory);

        var statuses = new List<ApiResult>();
        for (var i = 0; i < 5; i++)
        {
            statuses.Add(await salon.BookAsync(Salon.AtLocal(salon.LocalDate(1), "10:00").AddHours(i), salon.StaffId, phone: $"010{i:D8}"));
        }

        statuses.Take(3).ShouldAllBe(r => r.Status == 201);
        var limited = statuses[3];
        limited.Status.ShouldBe(429, limited.ToString());
        limited.Code.ShouldBe("rate_limited");
        limited.ContentType.ShouldBe("application/problem+json");
        int.Parse(limited.Header("Retry-After")!).ShouldBeGreaterThan(0);
        statuses[4].Status.ShouldBe(429);
    }

    [Fact]
    public async Task Guest_cancellation_shares_the_booking_write_budget()
    {
        await using var factory = await TinyLimitsAsync();
        var salon = await Scenario.CreateSalonAsync(factory);
        var booking = await salon.BookOkAsync(Salon.AtLocal(salon.LocalDate(1), "10:00"), salon.StaffId); // 1 of 3

        var cancels = new List<ApiResult>();
        for (var i = 0; i < 3; i++)
        {
            cancels.Add(await salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, salon.ManageToken(booking)));
        }

        cancels.Select(c => c.Status).ShouldBe([200, 200, 429]);
    }

    [Fact]
    public async Task Public_reads_and_auth_endpoints_have_their_own_limits()
    {
        await using var factory = await TinyLimitsAsync();
        var client = factory.CreateApiClient();

        var reads = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            reads.Add((await client.GetAsync("/api/v1/public/businesses/some-biz")).Status);
        }

        var logins = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            logins.Add((await client.PostAsync("/api/v1/auth/login", new { email = "a@b.com", password = "x" })).Status);
        }

        reads.ShouldBe([404, 404, 404, 404, 429, 429]);
        logins.ShouldBe([401, 401, 401, 429, 429]);
    }

    [Fact]
    public async Task Health_and_internal_jobs_are_never_limited()
    {
        await using var factory = await TinyLimitsAsync();
        var client = factory.CreateApiClient();

        var health = new List<int>();
        var jobs = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            health.Add((await client.GetAsync("/health")).Status);
            jobs.Add((await factory.RunJobsAsync()).Status);
        }

        health.ShouldAllBe(s => s == 200);
        jobs.ShouldAllBe(s => s == 200);
    }

    [Fact]
    public async Task A_spoofed_X_Forwarded_For_does_not_reset_the_limit_by_default()
    {
        await using var factory = await TinyLimitsAsync();
        var client = factory.CreateApiClient();

        var statuses = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            statuses.Add((await client.PostAsync(
                "/api/v1/auth/login", new { email = "a@b.com", password = "x" }, ("X-Forwarded-For", $"203.0.113.{i + 1}"))).Status);
        }

        statuses.ShouldBe([401, 401, 401, 429, 429]);
    }

    [Fact]
    public async Task Behind_a_trusted_proxy_limits_are_per_forwarded_client_IP()
    {
        await using var factory = await TinyLimitsAsync(trustForwardedHeaders: true);
        var client = factory.CreateApiClient();

        for (var i = 0; i < 4; i++)
        {
            (await client.GetAsync("/api/v1/public/businesses/some-biz", ("X-Forwarded-For", "203.0.113.10"))).Status.ShouldBe(404);
        }

        (await client.GetAsync("/api/v1/public/businesses/some-biz", ("X-Forwarded-For", "203.0.113.10"))).Status.ShouldBe(429);
        (await client.GetAsync("/api/v1/public/businesses/some-biz", ("X-Forwarded-For", "203.0.113.99"))).Status.ShouldBe(404); // another client
    }

    [Fact]
    public async Task Limits_can_be_switched_off()
    {
        await using var factory = await ApiFactory.CreateAsync(c =>
        {
            c["RateLimiting:Enabled"] = "false";
            c["RateLimiting:PublicReadPerMinute"] = "1";
        });
        var client = factory.CreateApiClient();

        for (var i = 0; i < 5; i++)
        {
            (await client.GetAsync("/api/v1/public/businesses/some-biz")).Status.ShouldBe(404);
        }
    }
}

public sealed class CorsTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;

    public async Task InitializeAsync() => _factory = await ApiFactory.CreateAsync();

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task A_configured_origin_gets_CORS_headers_and_other_origins_do_not()
    {
        var client = _factory.CreateApiClient();

        var allowed = await client.GetAsync("/api/v1/public/businesses/some-biz", ("Origin", "http://localhost:3000"));
        var other = await client.GetAsync("/api/v1/public/businesses/some-biz", ("Origin", "https://evil.example"));

        allowed.Header("Access-Control-Allow-Origin").ShouldBe("http://localhost:3000");
        allowed.Header("Access-Control-Allow-Credentials").ShouldBeNull();
        other.Header("Access-Control-Allow-Origin").ShouldBeNull();
    }

    [Fact]
    public async Task Preflight_allows_any_header_and_method_for_the_configured_origin()
    {
        var client = _factory.CreateApiClient();

        var preflight = await client.SendAsync(
            HttpMethod.Options,
            "/api/v1/public/businesses/some-biz/appointments",
            null,
            ("Origin", "http://localhost:3000"),
            ("Access-Control-Request-Method", "POST"),
            ("Access-Control-Request-Headers", "content-type,idempotency-key,x-manage-token"));

        preflight.Status.ShouldBeOneOf(200, 204);
        preflight.Header("Access-Control-Allow-Origin").ShouldBe("http://localhost:3000");
        preflight.Header("Access-Control-Allow-Headers").ShouldNotBeNull().ToLowerInvariant().ShouldContain("idempotency-key");
    }

    [Fact]
    public async Task The_replay_and_retry_headers_are_exposed_to_browsers()
    {
        var salon = await Scenario.CreateSalonAsync(_factory);
        var start = Salon.AtLocal(salon.LocalDate(1), "10:00");
        var request = salon.BookingBody(start, salon.StaffId);
        var headers = new[] { ("Origin", "http://localhost:3000"), ("Idempotency-Key", "cors-expose-1") };
        await salon.Guest.SendAsync(HttpMethod.Post, $"/api/v1/public/businesses/{salon.Slug}/appointments", request, headers);

        var replay = await salon.Guest.SendAsync(HttpMethod.Post, $"/api/v1/public/businesses/{salon.Slug}/appointments", request, headers);

        replay.Header("Access-Control-Expose-Headers").ShouldNotBeNull().ToLowerInvariant().ShouldContain("idempotent-replayed");
    }
}
