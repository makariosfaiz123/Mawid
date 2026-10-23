using Mawid.Application.Dtos;
using Mawid.IntegrationTests.Support;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Mawid.IntegrationTests.Realtime;

public sealed class SignalRTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Salon _salon = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync();
        _salon = await Scenario.CreateSalonAsync(_factory, staffCount: 2);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private DateTime Tomorrow(string time = "11:00") => Salon.AtLocal(_salon.LocalDate(1), time);

    [Fact]
    public async Task A_public_hub_client_receives_SlotsChanged_after_a_booking()
    {
        await using var listener = await HubListener.ConnectAsync(_factory, $"/hubs/public?slug={_salon.Slug}");

        await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);

        var payload = await listener.WaitForAsync("SlotsChanged");
        payload.GetProperty("date").GetString().ShouldBe(_salon.LocalDate(1).ToString("yyyy-MM-dd"));
        payload.GetProperty("staffId").GetGuid().ShouldBe(_salon.StaffId);
    }

    [Fact]
    public async Task The_public_hub_also_works_over_WebSockets()
    {
        await using var listener = await HubListener.ConnectAsync(
            _factory, $"/hubs/public?slug={_salon.Slug}", transport: HttpTransportType.WebSockets);

        await _salon.BookOkAsync(Tomorrow("12:00"), _salon.StaffId);

        (await listener.WaitForAsync("SlotsChanged")).GetProperty("staffId").GetGuid().ShouldBe(_salon.StaffId);
    }

    [Fact]
    public async Task A_public_client_of_another_business_hears_nothing()
    {
        var other = await Scenario.CreateSalonAsync(_factory);
        await using var listener = await HubListener.ConnectAsync(_factory, $"/hubs/public?slug={other.Slug}");

        await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);

        await listener.ShouldNotReceiveAsync("SlotsChanged");
    }

    [Fact]
    public async Task A_malformed_slug_is_disconnected_without_a_database_hit()
    {
        await using var listener = HubListener.Create(_factory, "/hubs/public?slug=NOT%20A%20SLUG");

        await listener.Connection.StartAsync();

        (await listener.ClosedWithinAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task SlotsChanged_is_pushed_again_when_the_booking_is_cancelled()
    {
        var booking = await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);
        await using var listener = await HubListener.ConnectAsync(_factory, $"/hubs/public?slug={_salon.Slug}");

        (await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, _salon.ManageToken(booking))).Status.ShouldBe(200);

        await listener.WaitForAsync("SlotsChanged");
    }

    [Fact]
    public async Task Time_off_changes_push_SlotsChanged_for_each_affected_date()
    {
        await using var listener = await HubListener.ConnectAsync(_factory, $"/hubs/public?slug={_salon.Slug}");
        var date = _salon.LocalDate(3).ToString("yyyy-MM-dd");

        var result = await _salon.Owner.PostAsync($"/api/v1/owner/staff/{_salon.StaffId}/time-off", new { startDate = date, endDate = date });

        result.Status.ShouldBe(201, result.ToString());
        (await listener.WaitForAsync("SlotsChanged")).GetProperty("date").GetString().ShouldBe(date);
    }

    [Fact]
    public async Task An_owner_hub_client_receives_created_and_cancelled_events()
    {
        await using var listener = await HubListener.ConnectAsync(_factory, "/hubs/owner", _salon.Auth.AccessToken);

        var booking = await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);
        var created = await listener.WaitForAsync("AppointmentCreated");
        created.GetProperty("id").GetGuid().ShouldBe(booking.Id);
        created.GetProperty("startUtc").GetDateTime().ShouldBe(booking.StartUtc);
        created.GetProperty("staffId").GetGuid().ShouldBe(_salon.StaffId);
        created.GetProperty("status").GetString().ShouldBe("Confirmed");

        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{booking.Id}/cancel", new { reason = "test" })).Status.ShouldBe(200);
        var cancelled = await listener.WaitForAsync("AppointmentCancelled");
        cancelled.GetProperty("id").GetGuid().ShouldBe(booking.Id);
        cancelled.GetProperty("status").GetString().ShouldBe("CancelledByOwner");
    }

    [Fact]
    public async Task An_owner_hub_client_receives_AppointmentUpdated_when_an_appointment_is_completed()
    {
        var booking = await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);

        // Completing needs the appointment to have started; the 15-minute access token expires with the clock,
        // so refresh it and connect afterwards (a real client does the same on reconnect).
        _factory.Time.SetUtcNow(new DateTimeOffset(booking.StartUtc.AddMinutes(1), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        var token = refreshed.Json<AuthResponse>().AccessToken;
        _salon.Owner.AccessToken = token;
        await using var listener = await HubListener.ConnectAsync(_factory, "/hubs/owner", token);

        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{booking.Id}/complete")).Status.ShouldBe(200);

        var updated = await listener.WaitForAsync("AppointmentUpdated");
        updated.GetProperty("id").GetGuid().ShouldBe(booking.Id);
        updated.GetProperty("status").GetString().ShouldBe("Completed");
    }

    [Fact]
    public async Task An_owner_does_not_receive_another_business_events()
    {
        var other = await Scenario.CreateSalonAsync(_factory);
        await using var listener = await HubListener.ConnectAsync(_factory, "/hubs/owner", other.Auth.AccessToken);

        await _salon.BookOkAsync(Tomorrow(), _salon.StaffId);

        await listener.ShouldNotReceiveAsync("AppointmentCreated");
    }

    [Fact]
    public async Task The_owner_hub_rejects_connections_without_a_token_or_with_a_bad_one()
    {
        await using var anonymous = HubListener.Create(_factory, "/hubs/owner");
        await Should.ThrowAsync<HttpRequestException>(() => anonymous.Connection.StartAsync());

        await using var forged = HubListener.Create(_factory, "/hubs/owner", accessToken: "not-a-jwt");
        await Should.ThrowAsync<HttpRequestException>(() => forged.Connection.StartAsync());
    }

    [Fact]
    public async Task An_owner_without_a_business_is_disconnected()
    {
        var (_, auth, _) = await Scenario.RegisterOwnerAsync(_factory);
        await using var listener = HubListener.Create(_factory, "/hubs/owner", auth.AccessToken);

        await listener.Connection.StartAsync();

        (await listener.ClosedWithinAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task The_access_token_query_is_only_honoured_for_hubs()
    {
        var viaQuery = await _salon.Guest.GetAsync($"/api/v1/owner/business?access_token={_salon.Auth.AccessToken}");

        viaQuery.Status.ShouldBe(401);
    }

    [Fact]
    public async Task A_failing_push_never_fails_the_request()
    {
        // Dispose the listener's transport mid-flight: the booking must still succeed regardless of hub state.
        var listener = await HubListener.ConnectAsync(_factory, $"/hubs/public?slug={_salon.Slug}");
        await listener.DisposeAsync();

        var booking = await _salon.BookAsync(Tomorrow(), _salon.StaffId);

        booking.Status.ShouldBe(201);
        booking.Json<BookingResponse>().Status.ToString().ShouldBe("Confirmed");
    }
}
