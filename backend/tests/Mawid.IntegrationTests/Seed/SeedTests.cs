using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.Infrastructure.Persistence;
using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Mawid.IntegrationTests.Seed;

public sealed class SeedTests : IAsyncLifetime
{
    private const string DemoEmail = "demo@mawid.app";
    private const string DemoPassword = "Demo@12345";

    private ApiFactory _factory = null!;

    public async Task InitializeAsync() =>
        _factory = await ApiFactory.CreateAsync(
            settings =>
            {
                settings["Features:SeedDemoData"] = "true";
                settings["Seed:DemoOwnerEmail"] = DemoEmail;
                settings["Seed:DemoOwnerPassword"] = DemoPassword;
            },
            start: ApiFactory.SundayMorning);

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task RunInitializerAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(default);
    }

    [Fact]
    public async Task Starting_the_app_seeds_one_demo_business()
    {
        _ = _factory.Services; // boots the host, which runs the initializer

        (await _factory.QueryDbAsync(db => db.Businesses.CountAsync(b => b.Slug == "demo-salon"))).ShouldBe(1);
    }

    [Fact]
    public async Task Running_the_initializer_again_leaves_exactly_one_demo_business()
    {
        _ = _factory.Services;
        var before = await Snapshot();

        await RunInitializerAsync();
        await RunInitializerAsync();

        (await Snapshot()).ShouldBe(before);
        (await _factory.QueryDbAsync(db => db.Businesses.CountAsync())).ShouldBe(1);
        (await _factory.QueryDbAsync(db => db.Users.CountAsync(u => u.Email == DemoEmail))).ShouldBe(1);
    }

    private Task<(int Services, int Staff, int Appointments, int Slots, int Outbox)> Snapshot() =>
        _factory.QueryDbAsync(async db => (
            await db.Services.CountAsync(),
            await db.StaffMembers.CountAsync(),
            await db.Appointments.CountAsync(),
            await db.AppointmentSlots.CountAsync(),
            await db.EmailOutbox.CountAsync()));

    [Fact]
    public async Task The_demo_owner_can_sign_in_and_owns_the_demo_business()
    {
        var client = _factory.CreateApiClient();

        var login = await client.PostAsync("/api/v1/auth/login", new { email = DemoEmail, password = DemoPassword });

        login.Status.ShouldBe(200, login.ToString());
        client.AccessToken = login.Json<AuthResponse>().AccessToken;
        var me = (await client.GetAsync("/api/v1/auth/me")).Json<MeResponse>();
        me.HasBusiness.ShouldBeTrue();
        me.Business!.Slug.ShouldBe("demo-salon");
        me.Business.Name.ShouldBe("صالون النخبة");
    }

    [Fact]
    public async Task The_catalog_matches_the_spec()
    {
        var page = (await _factory.CreateApiClient().GetAsync("/api/v1/public/businesses/demo-salon")).Json<PublicBusinessDto>();

        page.TimeZoneId.ShouldBe("Africa/Cairo");
        page.IsAcceptingBookings.ShouldBeTrue();
        page.BookingRules.ShouldBe(new BookingRulesDto(120, 60, 240));
        page.Services.Select(s => (s.Name, s.DurationMinutes, s.Price)).ShouldBe(
        [
            ("قص شعر", 30, 150m), ("حلاقة دقن", 15, 80m), ("قص + دقن", 45, 200m), ("صبغة", 90, 400m),
        ]);
        page.Staff.Select(s => s.Name).ShouldBe(["أحمد", "محمود", "يوسف"]);

        var colour = page.Services.Single(s => s.Name == "صبغة").Id;
        page.Staff.Where(s => s.ServiceIds.Contains(colour)).Select(s => s.Name).ShouldBe(["أحمد", "يوسف"]);
        page.Staff.ShouldAllBe(s => page.Services.Take(3).All(x => s.ServiceIds.Contains(x.Id)));
    }

    [Fact]
    public async Task Hours_are_Saturday_to_Thursday_with_a_break_and_Friday_off()
    {
        var owner = _factory.CreateApiClient();
        owner.AccessToken = (await owner.PostAsync("/api/v1/auth/login", new { email = DemoEmail, password = DemoPassword })).Json<AuthResponse>().AccessToken;
        var staff = (await owner.GetAsync("/api/v1/owner/staff")).Json<List<StaffDto>>();

        foreach (var member in staff)
        {
            var hours = (await owner.GetAsync($"/api/v1/owner/staff/{member.Id}/working-hours")).Json<WorkingHoursDto>();
            hours.Intervals.Count.ShouldBe(12);
            hours.Intervals.ShouldNotContain(i => i.DayOfWeek == (int)DayOfWeek.Friday);
            hours.Intervals.Where(i => i.DayOfWeek == (int)DayOfWeek.Sunday).Select(i => (i.Start, i.End))
                .ShouldBe([("10:00", "14:00"), ("15:00", "20:00")]);
        }
    }

    [Fact]
    public async Task One_staff_member_has_a_three_day_time_off_starting_next_week()
    {
        var leave = await _factory.QueryDbAsync(db => db.TimeOffs.SingleAsync());

        leave.StartDate.ShouldBe(new DateOnly(2026, 11, 8));
        (leave.EndDate.DayNumber - leave.StartDate.DayNumber + 1).ShouldBe(3);
    }

    [Fact]
    public async Task Sample_appointments_are_consistent_with_the_slot_table()
    {
        var rows = await _factory.QueryDbAsync(db => db.Appointments.Include(a => a.Slots).ToListAsync());
        var now = _factory.Time.GetUtcNow().UtcDateTime;

        var future = rows.Where(a => a.StartUtc > now).ToList();
        future.Count.ShouldBeInRange(6, 10);
        future.Select(a => a.Status).Distinct().Count().ShouldBeGreaterThan(1); // mixed statuses
        rows.Count(a => a.Status == AppointmentStatus.Completed).ShouldBe(3);
        rows.Count(a => a.Status == AppointmentStatus.NoShow).ShouldBe(1);

        foreach (var appointment in rows)
        {
            var expected = appointment.IsCancelled ? 0 : appointment.DurationMinutes / 15;
            appointment.Slots.Count.ShouldBe(expected, $"{appointment.ServiceName} {appointment.Status}");
        }

        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync())).ShouldBe(0); // no emails to invented customers
    }

    [Fact]
    public async Task The_demo_business_is_bookable_straight_away()
    {
        var guest = _factory.CreateApiClient();
        var page = (await guest.GetAsync("/api/v1/public/businesses/demo-salon")).Json<PublicBusinessDto>();
        var cut = page.Services.Single(s => s.Name == "قص شعر");

        var days = (await guest.GetAsync(
            $"/api/v1/public/businesses/demo-salon/availability/days?serviceId={cut.Id}&from=2026-11-01&to=2026-11-14")).Json<AvailabilityDaysDto>();
        days.Days.ShouldNotBeEmpty();
        days.Days.ShouldNotContain(d => d.Date.DayOfWeek == DayOfWeek.Friday);

        var date = days.Days[0].Date.ToString("yyyy-MM-dd");
        var slots = (await guest.GetAsync(
            $"/api/v1/public/businesses/demo-salon/availability/slots?serviceId={cut.Id}&date={date}")).Json<AvailabilitySlotsDto>();
        var booking = await guest.PostAsync("/api/v1/public/businesses/demo-salon/appointments", new
        {
            serviceId = cut.Id,
            startUtc = slots.Slots[^1].StartUtc,
            customer = new { name = "ضيف تجريبي", phone = "01512345678", email = "guest@example.com" },
            language = "ar",
        });

        booking.Status.ShouldBe(201, booking.ToString());
    }
}
