using Mawid.Application.Dtos;
using NodaTime;

namespace Mawid.IntegrationTests.Support;

/// <summary>A signed-in owner who has created a business through the API.</summary>
public sealed class Salon
{
    public required ApiFactory Factory { get; init; }
    public required ApiClient Owner { get; init; }
    public required ApiClient Guest { get; init; }
    public required string Email { get; init; }
    public required string Slug { get; init; }
    public required AuthResponse Auth { get; init; }
    public required ServiceDto Service { get; init; }
    public required List<StaffDto> Staff { get; init; }

    public Guid StaffId => Staff[0].Id;

    public static readonly DateTimeZone Cairo = DateTimeZoneProviders.Tzdb["Africa/Cairo"];

    /// <summary>A business-local date relative to the factory's "now".</summary>
    public DateOnly LocalDate(int daysFromToday) =>
        Instant.FromDateTimeOffset(Factory.Time.GetUtcNow()).InZone(Cairo).Date.PlusDays(daysFromToday).ToDateOnly();

    /// <summary>The UTC instant of a business-local wall-clock time.</summary>
    public static DateTime AtLocal(DateOnly date, string time)
    {
        var local = date.ToDateTime(TimeOnly.ParseExact(time, "HH:mm"));
        return Cairo.AtStrictly(LocalDateTime.FromDateTime(local)).ToInstant().ToDateTimeUtc();
    }

    public object BookingBody(DateTime startUtc, Guid? staffId = null, string phone = "01012345678",
        string email = "guest@example.com", string name = "Guest Customer", Guid? serviceId = null) => new
        {
            serviceId = serviceId ?? Service.Id,
            staffId,
            startUtc,
            customer = new { name, phone, email },
            language = "en",
        };

    public Task<ApiResult> BookAsync(
        DateTime startUtc, Guid? staffId = null, string phone = "01012345678", string? idempotencyKey = null,
        string email = "guest@example.com", Guid? serviceId = null) =>
        Guest.PostAsync(
            $"/api/v1/public/businesses/{Slug}/appointments",
            BookingBody(startUtc, staffId, phone, email, serviceId: serviceId),
            idempotencyKey is null ? [] : [("Idempotency-Key", idempotencyKey)]);

    public async Task<BookingResponse> BookOkAsync(
        DateTime startUtc, Guid? staffId = null, string phone = "01012345678", string? idempotencyKey = null)
    {
        var result = await BookAsync(startUtc, staffId, phone, idempotencyKey);
        result.Status.ShouldBe(201, result.ToString());
        return result.Json<BookingResponse>();
    }

    public (string Name, string Value) ManageToken(BookingResponse booking) => ("X-Manage-Token", booking.ManageToken);
}

public static class Scenario
{
    private static int _counter;

    public static string UniqueSuffix() =>
        $"{Interlocked.Increment(ref _counter):x}{Guid.NewGuid():N}"[..10];

    /// <summary>Registers an owner (no business yet).</summary>
    public static async Task<(ApiClient Client, AuthResponse Auth, string Email)> RegisterOwnerAsync(
        ApiFactory factory, string? email = null, string password = "Passw0rd1")
    {
        email ??= $"owner-{UniqueSuffix()}@example.com";
        var client = factory.CreateApiClient();
        var result = await client.PostAsync("/api/v1/auth/register", new { email, password, fullName = "Test Owner" });
        result.Status.ShouldBe(201, result.ToString());
        var auth = result.Json<AuthResponse>();
        client.AccessToken = auth.AccessToken;
        return (client, auth, email);
    }

    /// <summary>
    /// Owner + business + one 30-minute service + <paramref name="staffCount"/> staff members who offer it and work
    /// every day 10:00–14:00 and 15:00–20:00 (business-local), so tests never depend on the weekday.
    /// </summary>
    public static async Task<Salon> CreateSalonAsync(ApiFactory factory, int staffCount = 1, int serviceMinutes = 30)
    {
        var (owner, auth, email) = await RegisterOwnerAsync(factory);
        var slug = $"salon-{UniqueSuffix()}";

        var business = await owner.PostAsync("/api/v1/owner/business", new { name = "Test Salon", slug, phone = "+201000000000", address = "1 Test St" });
        business.Status.ShouldBe(201, business.ToString());

        var service = await owner.PostAsync("/api/v1/owner/services", new { name = "Haircut", durationMinutes = serviceMinutes, price = 150 });
        service.Status.ShouldBe(201, service.ToString());
        var serviceDto = service.Json<ServiceDto>();

        var staff = new List<StaffDto>();
        var intervals = Enumerable.Range(0, 7)
            .SelectMany(day => new[]
            {
                new { dayOfWeek = day, start = "10:00", end = "14:00" },
                new { dayOfWeek = day, start = "15:00", end = "20:00" },
            })
            .ToArray();
        for (var i = 0; i < staffCount; i++)
        {
            var created = await owner.PostAsync("/api/v1/owner/staff", new { name = $"Staff {(char)('A' + i)}" });
            created.Status.ShouldBe(201, created.ToString());
            var member = created.Json<StaffDto>();
            (await owner.PutAsync($"/api/v1/owner/staff/{member.Id}/services", new { serviceIds = new[] { serviceDto.Id } })).Status.ShouldBe(200);
            (await owner.PutAsync($"/api/v1/owner/staff/{member.Id}/working-hours", new { intervals })).Status.ShouldBe(200);
            staff.Add(member);
        }

        return new Salon
        {
            Factory = factory,
            Owner = owner,
            Guest = factory.CreateApiClient(),
            Email = email,
            Slug = slug,
            Auth = auth,
            Service = serviceDto,
            Staff = staff,
        };
    }
}
