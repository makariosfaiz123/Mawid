using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Mawid.IntegrationTests.Api;

/// <summary>Hostile, extreme and simultaneous requests: the API must answer with a clear 4xx, never a 500.</summary>
public sealed class EdgeCaseTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Salon _salon = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync(start: ApiFactory.SundayMorning);
        _salon = await Scenario.CreateSalonAsync(_factory);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static void ShouldBeValidationError(ApiResult result, string what)
    {
        result.Status.ShouldBe(400, $"{what} → {result}");
        result.Code.ShouldBe("validation_failed", what);
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("9999-12-31")]
    public async Task Extreme_dates_are_validation_errors(string date)
    {
        var guest = _factory.CreateApiClient();
        var availability = $"/api/v1/public/businesses/{_salon.Slug}/availability";

        ShouldBeValidationError(await guest.GetAsync($"{availability}/slots?serviceId={_salon.Service.Id}&date={date}"), "slots");
        ShouldBeValidationError(await guest.GetAsync($"{availability}/days?serviceId={_salon.Service.Id}&from={date}&to={date}"), "days");
        ShouldBeValidationError(await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}"), "appointments");
        ShouldBeValidationError(await _salon.Owner.GetAsync($"/api/v1/owner/dashboard/summary?from={date}&to={date}"), "dashboard");
        ShouldBeValidationError(await _salon.Owner.GetAsync($"/api/v1/owner/dashboard/summary?from={date}"), "dashboard, from only");
        ShouldBeValidationError(await _salon.Owner.GetAsync($"/api/v1/owner/dashboard/summary?to={date}"), "dashboard, to only");

        var staffTimeOff = $"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off";
        ShouldBeValidationError(await _salon.Owner.PostAsync(staffTimeOff, new { startDate = date, endDate = date }), "time off");
        (await _factory.QueryDbAsync(db => db.TimeOffs.CountAsync())).ShouldBe(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0001-01-01T00:00:00Z")]
    [InlineData("9999-12-31T23:45:00Z")]
    public async Task Extreme_or_missing_booking_times_are_validation_errors(string? startUtc)
    {
        object body = startUtc is null
            ? new { serviceId = _salon.Service.Id, customer = Customer() }
            : new { serviceId = _salon.Service.Id, startUtc, customer = Customer() };

        ShouldBeValidationError(
            await _factory.CreateApiClient().PostAsync($"/api/v1/public/businesses/{_salon.Slug}/appointments", body), "guest");
        ShouldBeValidationError(await _salon.Owner.PostAsync("/api/v1/owner/appointments", body), "owner");
    }

    private static object Customer() => new { name = "Sara Ali", phone = "01012345678", email = "sara@example.com" };

    [Fact]
    public async Task A_huge_page_number_is_a_validation_error()
    {
        var result = await _salon.Owner.GetAsync(
            "/api/v1/owner/appointments?from=2026-11-01&to=2026-11-30&page=2147483647&pageSize=100");

        ShouldBeValidationError(result, "page");
    }

    [Fact]
    public async Task A_null_working_interval_is_a_validation_error()
    {
        var result = await _salon.Owner.PutAsync(HoursPath, "{\"intervals\":[null]}");

        ShouldBeValidationError(result, "null interval");
    }

    private string HoursPath => $"/api/v1/owner/staff/{_salon.Staff[0].Id}/working-hours";

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("{")]
    [InlineData("")]
    public async Task Malformed_bodies_are_validation_errors_everywhere(string body)
    {
        var id = _salon.Staff[0].Id;
        (HttpMethod Method, string Path)[] endpoints =
        [
            (HttpMethod.Post, "/api/v1/auth/register"), (HttpMethod.Post, "/api/v1/auth/login"),
            (HttpMethod.Post, "/api/v1/auth/refresh"), (HttpMethod.Post, "/api/v1/auth/logout"),
            (HttpMethod.Post, "/api/v1/auth/forgot-password"), (HttpMethod.Post, "/api/v1/auth/reset-password"),
            (HttpMethod.Post, $"/api/v1/public/businesses/{_salon.Slug}/appointments"),
            (HttpMethod.Post, "/api/v1/owner/business"), (HttpMethod.Put, "/api/v1/owner/business"),
            (HttpMethod.Post, "/api/v1/owner/services"), (HttpMethod.Put, $"/api/v1/owner/services/{_salon.Service.Id}"),
            (HttpMethod.Post, "/api/v1/owner/staff"), (HttpMethod.Put, $"/api/v1/owner/staff/{id}"),
            (HttpMethod.Put, $"/api/v1/owner/staff/{id}/services"), (HttpMethod.Put, $"/api/v1/owner/staff/{id}/working-hours"),
            (HttpMethod.Post, $"/api/v1/owner/staff/{id}/time-off"), (HttpMethod.Post, "/api/v1/owner/appointments"),
        ];

        foreach (var (method, path) in endpoints)
        {
            ShouldBeValidationError(await _salon.Owner.SendAsync(method, path, body), $"{method} {path}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_working_hours_twice_at_once_never_duplicates_them(bool startEmpty)
    {
        if (startEmpty)
        {
            (await _salon.Owner.PutAsync(HoursPath, new { intervals = Array.Empty<object>() })).Status.ShouldBe(200);
        }

        var body = new { intervals = new[] { new { dayOfWeek = 1, start = "09:00", end = "12:00" } } };
        for (var round = 0; round < 5; round++)
        {
            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _salon.Owner.PutAsync(HoursPath, body)));
            ShouldAllBeOkOrConflict(results);
        }

        var staffId = _salon.Staff[0].Id;
        (await _factory.QueryDbAsync(db => db.WorkingHours.CountAsync(h => h.StaffId == staffId))).ShouldBe(1);
    }

    [Fact]
    public async Task Changing_staff_services_at_once_is_never_a_server_error()
    {
        var path = $"/api/v1/owner/staff/{_salon.Staff[0].Id}/services";
        for (var round = 0; round < 5; round++)
        {
            ShouldAllBeOkOrConflict(await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
                _salon.Owner.PutAsync(path, new { serviceIds = i % 2 == 0 ? new[] { _salon.Service.Id } : [] }))));
        }
    }

    [Fact]
    public async Task Deleting_a_time_off_twice_at_once_is_never_a_server_error()
    {
        for (var round = 0; round < 5; round++)
        {
            var created = await _salon.Owner.PostAsync(
                $"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off", new { startDate = "2026-11-10", endDate = "2026-11-11" });
            var id = created.Element.GetProperty("timeOff").GetProperty("id").GetGuid();

            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _salon.Owner.DeleteAsync($"/api/v1/owner/time-off/{id}")));

            results.ShouldAllBe(r => r.Status == 204 || r.Status == 404, string.Join("\n", results.Select(r => r.ToString())));
        }
    }

    [Fact]
    public async Task Registering_and_creating_a_business_twice_at_once_creates_one()
    {
        var email = $"twice-{Scenario.UniqueSuffix()}@example.com";
        var registrations = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => _factory.CreateApiClient()
            .PostAsync("/api/v1/auth/register", new { email, password = "Passw0rd1", fullName = "Omar" })));
        registrations.Count(r => r.Status == 201).ShouldBe(1);
        registrations.Where(r => r.Status != 201).ShouldAllBe(r => r.Code == "email_taken");

        var (owner, _, _) = await Scenario.RegisterOwnerAsync(_factory);
        var slug = $"twice-{Scenario.UniqueSuffix()}";
        var businesses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            owner.PostAsync("/api/v1/owner/business", new { name = "Twice", slug, phone = "+201000000000" })));
        businesses.Count(r => r.Status == 201).ShouldBe(1);
        businesses.Where(r => r.Status != 201).ShouldAllBe(r => r.Status == 409);
    }

    [Fact]
    public async Task Cancelling_twice_at_once_succeeds_and_sends_one_receipt()
    {
        var guest = _factory.CreateApiClient();
        var booked = await guest.PostAsync($"/api/v1/public/businesses/{_salon.Slug}/appointments",
            new { serviceId = _salon.Service.Id, startUtc = "2026-11-02T09:00:00Z", customer = Customer(), language = "en" });
        booked.Status.ShouldBe(201, booked.ToString());
        var id = booked.Element.GetProperty("id").GetGuid();
        var token = booked.Element.GetProperty("manageToken").GetString()!;

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            guest.PostAsync($"/api/v1/public/appointments/{id}/cancel", null, ("X-Manage-Token", token))));

        results.ShouldAllBe(r => r.Status == 200, string.Join("\n", results.Select(r => r.ToString())));
        _factory.Emails.Sent.Count(m => m.Subject.Contains("cancelled")).ShouldBe(1);
    }

    [Fact]
    public async Task A_hanging_email_provider_never_blocks_bookings_or_loses_an_email()
    {
        const int bookings = 120; // more than the 100 connections in the SQL pool
        _factory.Emails.OnSend = token => Task.Delay(Timeout.Infinite, token);
        var guest = _factory.CreateApiClient();

        var pending = Enumerable.Range(0, bookings).Select(i => guest.PostAsync(
            $"/api/v1/public/businesses/{_salon.Slug}/appointments",
            new
            {
                serviceId = _salon.Service.Id,
                startUtc = new DateTime(2026, 11, 2 + (i / 8), 8, 0, 0, DateTimeKind.Utc).AddMinutes(30 * (i % 8)),
                customer = new { name = "Sara Ali", phone = $"0101{i:D7}", email = $"sara{i}@example.com" },
            })).ToArray();
        var read = await guest.GetAsync($"/api/v1/public/businesses/{_salon.Slug}");
        var results = await Task.WhenAll(pending);

        read.Status.ShouldBe(200);
        results.ShouldAllBe(r => r.Status == 201, string.Join("\n", results.Where(r => r.Status != 201).Take(3).Select(r => r.ToString())));
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.SentAtUtc == null && m.Attempts == 0))).ShouldBe(bookings);

        _factory.Emails.OnSend = null;
        (await _factory.RunJobsAsync()).Status.ShouldBe(200);
        _factory.Emails.Sent.Select(m => m.To).Distinct().Count().ShouldBe(bookings);
    }

    [Fact]
    public async Task Emails_with_unusual_but_valid_characters_can_register()
    {
        var result = await _factory.CreateApiClient().PostAsync(
            "/api/v1/auth/register", new { email = $"o'neil-{Scenario.UniqueSuffix()}@example.com", password = "Passw0rd1", fullName = "O'Neil" });

        result.Status.ShouldBe(201, result.ToString());
    }

    private static void ShouldAllBeOkOrConflict(ApiResult[] results)
    {
        results.ShouldAllBe(
            r => r.Status == 200 || (r.Status == 409 && r.Code == "concurrency_conflict"),
            string.Join("\n", results.Select(r => r.ToString())));
        results.ShouldContain(r => r.Status == 200);
    }
}
