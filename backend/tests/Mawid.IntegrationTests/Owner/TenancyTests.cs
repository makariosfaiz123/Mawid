using Mawid.Application.Dtos;
using Mawid.IntegrationTests.Support;

namespace Mawid.IntegrationTests.Owner;

/// <summary>Owner B must never see or touch owner A's data: a foreign child id behaves exactly like a missing one (404).</summary>
public sealed class TenancyTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Salon _a = null!;
    private Salon _b = null!;
    private BookingResponse _booking = null!;
    private TimeOffDto _timeOff = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync(start: ApiFactory.SundayMorning);
        _a = await Scenario.CreateSalonAsync(_factory);
        _b = await Scenario.CreateSalonAsync(_factory);
        _booking = await _a.BookOkAsync(Salon.AtLocal(_a.LocalDate(1), "10:00"), _a.StaffId);
        var day = _a.LocalDate(5).ToString("yyyy-MM-dd");
        _timeOff = (await _a.Owner.PostAsync($"/api/v1/owner/staff/{_a.StaffId}/time-off", new { startDate = day, endDate = day }))
            .Json<TimeOffCreatedDto>().TimeOff;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static void ShouldBeNotFound(ApiResult result, string what)
    {
        result.Status.ShouldBe(404, $"{what}: {result}");
        result.Code.ShouldBe("not_found");
    }

    [Fact]
    public async Task Owner_B_cannot_use_owner_A_services()
    {
        var service = _a.Service.Id;
        var body = new { name = "Hijack", durationMinutes = 30, price = 1 };

        ShouldBeNotFound(await _b.Owner.PutAsync($"/api/v1/owner/services/{service}", body), "PUT service");
        ShouldBeNotFound(await _b.Owner.DeleteAsync($"/api/v1/owner/services/{service}"), "DELETE service");
        (await _b.Owner.GetAsync("/api/v1/owner/services")).Json<List<ServiceDto>>().ShouldNotContain(s => s.Id == service);
    }

    [Fact]
    public async Task Owner_B_cannot_use_owner_A_staff()
    {
        var staff = _a.StaffId;

        ShouldBeNotFound(await _b.Owner.PutAsync($"/api/v1/owner/staff/{staff}", new { name = "Hijack" }), "PUT staff");
        ShouldBeNotFound(await _b.Owner.DeleteAsync($"/api/v1/owner/staff/{staff}"), "DELETE staff");
        ShouldBeNotFound(await _b.Owner.PutAsync($"/api/v1/owner/staff/{staff}/services", new { serviceIds = new[] { _b.Service.Id } }), "PUT staff services");
        ShouldBeNotFound(await _b.Owner.GetAsync($"/api/v1/owner/staff/{staff}/working-hours"), "GET hours");
        ShouldBeNotFound(await _b.Owner.PutAsync($"/api/v1/owner/staff/{staff}/working-hours", new { intervals = Array.Empty<object>() }), "PUT hours");
        ShouldBeNotFound(await _b.Owner.GetAsync($"/api/v1/owner/staff/{staff}/time-off"), "GET time-off");
        ShouldBeNotFound(await _b.Owner.PostAsync($"/api/v1/owner/staff/{staff}/time-off", new { startDate = "2026-12-01", endDate = "2026-12-01" }), "POST time-off");
        (await _b.Owner.GetAsync("/api/v1/owner/staff")).Json<List<StaffDto>>().ShouldNotContain(s => s.Id == staff);

        (await _a.Owner.GetAsync($"/api/v1/owner/staff/{staff}/working-hours")).Json<WorkingHoursDto>().Intervals.Count.ShouldBe(14); // A is untouched
    }

    [Fact]
    public async Task Owner_B_cannot_assign_owner_A_services_to_their_own_staff()
    {
        ShouldBeNotFound(
            await _b.Owner.PutAsync($"/api/v1/owner/staff/{_b.StaffId}/services", new { serviceIds = new[] { _a.Service.Id } }),
            "foreign service id in a set");
    }

    [Fact]
    public async Task Owner_B_cannot_read_free_times_of_owner_A()
    {
        var date = _a.LocalDate(1).ToString("yyyy-MM-dd");

        ShouldBeNotFound(
            await _b.Owner.GetAsync($"/api/v1/owner/appointments/slots?serviceId={_a.Service.Id}&date={date}"), "foreign service");
        ShouldBeNotFound(
            await _b.Owner.GetAsync($"/api/v1/owner/appointments/slots?serviceId={_b.Service.Id}&staffId={_a.StaffId}&date={date}"), "foreign staff");
    }

    [Fact]
    public async Task Owner_B_cannot_delete_owner_A_time_off()
    {
        ShouldBeNotFound(await _b.Owner.DeleteAsync($"/api/v1/owner/time-off/{_timeOff.Id}"), "DELETE time-off");
        (await _a.Owner.GetAsync($"/api/v1/owner/staff/{_a.StaffId}/time-off")).Json<List<TimeOffDto>>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Owner_B_cannot_see_or_change_owner_A_appointments()
    {
        var id = _booking.Id;
        var date = _a.LocalDate(1).ToString("yyyy-MM-dd");

        ShouldBeNotFound(await _b.Owner.GetAsync($"/api/v1/owner/appointments/{id}"), "GET appointment");
        ShouldBeNotFound(await _b.Owner.PostAsync($"/api/v1/owner/appointments/{id}/cancel", new { reason = "x" }), "cancel");
        ShouldBeNotFound(await _b.Owner.PostAsync($"/api/v1/owner/appointments/{id}/complete"), "complete");
        ShouldBeNotFound(await _b.Owner.PostAsync($"/api/v1/owner/appointments/{id}/no-show"), "no-show");
        (await _b.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}")).Json<PagedResult<OwnerAppointmentDto>>().TotalCount.ShouldBe(0);
        (await _b.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&staffId={_a.StaffId}")).Json<PagedResult<OwnerAppointmentDto>>().TotalCount.ShouldBe(0);

        (await _a.Owner.GetAsync($"/api/v1/owner/appointments/{id}")).Json<OwnerAppointmentDto>().Status.ToString().ShouldBe("Confirmed");
    }

    [Fact]
    public async Task Owner_B_cannot_book_manually_on_owner_A_services_or_staff()
    {
        var start = Salon.AtLocal(_b.LocalDate(1), "12:00");

        var foreignService = await _b.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _a.Service.Id, startUtc = start, customer = new { name = "Walk-in", phone = "01012345678" },
        });
        var foreignStaff = await _b.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _b.Service.Id, staffId = _a.StaffId, startUtc = start, customer = new { name = "Walk-in", phone = "01012345678" },
        });

        ShouldBeNotFound(foreignService, "foreign service");
        ShouldBeNotFound(foreignStaff, "foreign staff");
    }

    [Fact]
    public async Task Public_endpoints_never_cross_businesses()
    {
        // B's page does not offer A's service or staff, however the ids are combined.
        var date = _b.LocalDate(1).ToString("yyyy-MM-dd");

        ShouldBeNotFound(await _b.Guest.GetAsync($"/api/v1/public/businesses/{_b.Slug}/availability/slots?serviceId={_a.Service.Id}&date={date}"), "foreign service slots");
        ShouldBeNotFound(await _b.Guest.GetAsync($"/api/v1/public/businesses/{_b.Slug}/availability/slots?serviceId={_b.Service.Id}&staffId={_a.StaffId}&date={date}"), "foreign staff slots");
        ShouldBeNotFound(await _b.BookAsync(Salon.AtLocal(_b.LocalDate(1), "10:00"), _a.StaffId), "booking with foreign staff");
        ShouldBeNotFound(await _b.BookAsync(Salon.AtLocal(_b.LocalDate(1), "10:00"), serviceId: _a.Service.Id), "booking with foreign service");
    }

    [Fact]
    public async Task The_business_id_is_never_taken_from_the_client()
    {
        // Extra properties and headers that look like tenancy hints are ignored: B still sees only B.
        var result = await _b.Owner.PostAsync(
            "/api/v1/owner/services",
            new { name = "Sneaky", durationMinutes = 30, price = 10, businessId = _a.Auth.User.Id },
            ("X-Business-Id", _a.Auth.User.Id.ToString()));

        result.Status.ShouldBe(201);
        (await _a.Owner.GetAsync("/api/v1/owner/services")).Json<List<ServiceDto>>().ShouldNotContain(s => s.Name == "Sneaky");
        (await _b.Owner.GetAsync("/api/v1/owner/services")).Json<List<ServiceDto>>().ShouldContain(s => s.Name == "Sneaky");
    }
}
