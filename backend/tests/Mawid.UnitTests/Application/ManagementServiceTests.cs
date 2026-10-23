using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.UnitTests.Support;
using static Mawid.UnitTests.Support.TestApp;

namespace Mawid.UnitTests.Application;

public sealed class ManagementServiceTests
{
    private readonly TestApp _app = new();

    private static readonly DateTime MondayTen = Local("2026-11-02", "10:00");

    // ----- business -----

    [Fact]
    public async Task An_owner_creates_one_business_and_gets_defaults()
    {
        _app.User.UserId = Guid.NewGuid();

        var created = (await _app.Businesses.CreateAsync(
            new CreateBusinessRequest("My Salon", "my-salon", "0100", "Cairo", null, null), default)).ShouldSucceed();

        created.TimeZoneId.ShouldBe("Africa/Cairo");
        created.MinNoticeMinutes.ShouldBe(120);
        created.MaxAdvanceDays.ShouldBe(60);
        created.CancellationCutoffMinutes.ShouldBe(240);
        created.IsActive.ShouldBeTrue();

        (await _app.Businesses.CreateAsync(
            new CreateBusinessRequest("Second", "second-one", null, null, null, null), default)).ShouldFailWith("business_already_exists");
    }

    [Fact]
    public async Task A_slug_already_in_use_by_another_owner_is_slug_taken()
    {
        await _app.SeedAsync();
        _app.User.UserId = Guid.NewGuid();

        var result = await _app.Businesses.CreateAsync(
            new CreateBusinessRequest("Copy", BusinessSlug, null, null, null, null), default);

        result.ShouldFailWith("slug_taken");
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Has-Upper")]
    [InlineData("under_score")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("double--hyphen")]
    [InlineData("api")]
    [InlineData("dashboard")]
    [InlineData("www")]
    public async Task Invalid_or_reserved_slugs_are_rejected(string slug)
    {
        _app.User.UserId = Guid.NewGuid();

        var result = await _app.Businesses.CreateAsync(new CreateBusinessRequest("Valid Name", slug, null, null, null, null), default);

        result.ShouldFailWith("validation_failed");
        result.Error!.Errors!.Keys.ShouldContain("slug");
    }

    [Fact]
    public async Task An_unknown_time_zone_is_rejected()
    {
        _app.User.UserId = Guid.NewGuid();

        var result = await _app.Businesses.CreateAsync(
            new CreateBusinessRequest("Valid Name", "valid-slug", null, null, null, "Mars/Olympus"), default);

        result.ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Update_changes_rules_but_never_the_slug_or_time_zone()
    {
        var f = await _app.SeedAsync();

        var updated = (await _app.Businesses.UpdateAsync(
            new UpdateBusinessRequest("Renamed", "desc", "0100", "Alex", 30, 14, 60, false), default)).ShouldSucceed();

        updated.Name.ShouldBe("Renamed");
        updated.MinNoticeMinutes.ShouldBe(30);
        updated.IsActive.ShouldBeFalse();
        updated.Slug.ShouldBe(BusinessSlug);
        updated.TimeZoneId.ShouldBe("Africa/Cairo");
        f.Business.Name.ShouldBe("Renamed");

        (await _app.Businesses.UpdateAsync(
            new UpdateBusinessRequest("Renamed", null, null, null, 120, 91, 240, true), default)).ShouldFailWith("validation_failed");
        (await _app.Businesses.UpdateAsync(
            new UpdateBusinessRequest("Renamed", null, null, null, 120, 0, 240, true), default)).ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Owner_endpoints_require_a_business()
    {
        _app.User.UserId = Guid.NewGuid();

        (await _app.Businesses.GetOwnAsync(default)).ShouldFailWith("forbidden");
        (await _app.Catalog.ListAsync(default)).ShouldFailWith("forbidden");
        (await _app.StaffManagement.ListAsync(default)).ShouldFailWith("forbidden");
        (await _app.Dashboard.GetSummaryAsync(null, null, default)).ShouldFailWith("forbidden");

        _app.User.UserId = null;
        (await _app.Businesses.GetOwnAsync(default)).ShouldFailWith("unauthorized");
    }

    [Fact]
    public async Task The_public_business_view_lists_only_active_services_and_staff()
    {
        var f = await _app.SeedAsync();
        f.Colour.Archive();
        f.C.Archive();

        var view = (await _app.Businesses.GetPublicAsync(BusinessSlug, default)).ShouldSucceed();

        view.IsAcceptingBookings.ShouldBeTrue();
        view.BookingRules.MinNoticeMinutes.ShouldBe(120);
        view.Services.Select(s => s.Name).ShouldBe(["Haircut"]);
        view.Staff.Select(s => s.Name).ShouldBe(["Ahmed", "Mahmoud"]);
        view.Staff.ShouldAllBe(s => s.ServiceIds.Count == 1 && s.ServiceIds[0] == f.Haircut.Id);

        (await _app.Businesses.GetPublicAsync("unknown-biz", default)).ShouldFailWith("not_found");
        (await _app.Businesses.GetPublicAsync("NOT A SLUG", default)).ShouldFailWith("not_found");
    }

    // ----- services -----

    [Fact]
    public async Task Service_crud_validates_duration_and_price()
    {
        await _app.SeedAsync();

        var created = (await _app.Catalog.CreateAsync(new UpsertServiceRequest("Massage", null, 60, 250.50m, null, null), default)).ShouldSucceed();
        created.IsActive.ShouldBeTrue();
        created.SortOrder.ShouldBe(2);

        var bad = await _app.Catalog.CreateAsync(new UpsertServiceRequest("X", null, 20, -5m, null, null), default);
        bad.ShouldFailWith("validation_failed");
        bad.Error!.Errors!.Keys.ShouldBe(["name", "durationMinutes", "price"], ignoreOrder: true);

        (await _app.Catalog.CreateAsync(new UpsertServiceRequest("Long", null, 495, 1m, null, null), default)).ShouldFailWith("validation_failed");
        (await _app.Catalog.CreateAsync(new UpsertServiceRequest("Cheap", null, 15, 0m, null, null), default)).ShouldSucceed();
    }

    [Fact]
    public async Task Archiving_a_service_with_upcoming_bookings_is_blocked_until_they_are_gone()
    {
        var f = await _app.SeedAsync();
        var booking = await _app.BookOnlineAsync(f, MondayTen, f.A.Id);

        (await _app.Catalog.ArchiveAsync(f.Haircut.Id, default)).ShouldFailWith("has_upcoming_appointments");
        (await _app.Catalog.UpdateAsync(
            f.Haircut.Id, new UpsertServiceRequest("Haircut", null, 30, 150m, null, false), default)).ShouldFailWith("has_upcoming_appointments");

        await _app.Booking.CancelPublicAsync(booking.Appointment.Id, booking.Appointment.ManageToken, default);
        (await _app.Catalog.ArchiveAsync(f.Haircut.Id, default)).ShouldSucceed();
        f.Haircut.IsActive.ShouldBeFalse();

        var reactivated = (await _app.Catalog.UpdateAsync(
            f.Haircut.Id, new UpsertServiceRequest("Haircut", null, 30, 150m, null, true), default)).ShouldSucceed();
        reactivated.IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task A_service_of_another_business_is_not_found()
    {
        var f = await _app.SeedAsync();
        var otherOwner = Guid.NewGuid();
        var other = Business.Create(otherOwner, "Other", "other-biz", null, null, null, "Africa/Cairo", _app.NowUtc);
        _app.Store.Add(other);
        await _app.Store.SaveChangesAsync(default);
        var catalog = new Mawid.Application.Services.CatalogService(
            _app.Store, _app.Store, _app.Store,
            new Mawid.Application.Services.CurrentBusinessAccessor(new FakeCurrentUser { UserId = otherOwner }, _app.Store),
            _app.Time);

        (await catalog.UpdateAsync(f.Haircut.Id, new UpsertServiceRequest("Hijack", null, 30, 1m, null, null), default)).ShouldFailWith("not_found");
        (await catalog.ArchiveAsync(f.Haircut.Id, default)).ShouldFailWith("not_found");
        (await catalog.ListAsync(default)).ShouldSucceed().ShouldBeEmpty();
        f.Haircut.Name.ShouldBe("Haircut");
    }

    // ----- staff -----

    [Fact]
    public async Task Staff_crud_and_service_assignment()
    {
        var f = await _app.SeedAsync();

        var created = (await _app.StaffManagement.CreateAsync(new UpsertStaffRequest("Karim", "0100", null, null), default)).ShouldSucceed();
        var assigned = (await _app.StaffManagement.SetServicesAsync(
            created.Id, new SetStaffServicesRequest([f.Haircut.Id, f.Colour.Id, f.Haircut.Id]), default)).ShouldSucceed();
        assigned.ServiceIds.ShouldBe([f.Haircut.Id, f.Colour.Id], ignoreOrder: true);

        (await _app.StaffManagement.SetServicesAsync(
            created.Id, new SetStaffServicesRequest([Guid.NewGuid()]), default)).ShouldFailWith("not_found");

        var replaced = (await _app.StaffManagement.SetServicesAsync(
            created.Id, new SetStaffServicesRequest([f.Colour.Id]), default)).ShouldSucceed();
        replaced.ServiceIds.ShouldBe([f.Colour.Id]);

        (await _app.StaffManagement.CreateAsync(new UpsertStaffRequest("K", null, null, null), default)).ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Deactivating_staff_with_upcoming_bookings_is_blocked()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id);

        (await _app.StaffManagement.ArchiveAsync(f.A.Id, default)).ShouldFailWith("has_upcoming_appointments");
        (await _app.StaffManagement.ArchiveAsync(f.B.Id, default)).ShouldSucceed();
        f.B.IsActive.ShouldBeFalse();
    }

    [Fact]
    public async Task Working_hours_are_replaced_atomically_and_returned_sorted()
    {
        var f = await _app.SeedAsync();

        var saved = (await _app.StaffManagement.ReplaceWorkingHoursAsync(f.A.Id, new ReplaceWorkingHoursRequest(
        [
            new WorkingIntervalRequest(2, "15:00", "18:00"),
            new WorkingIntervalRequest(2, "09:00", "13:00"),
            new WorkingIntervalRequest(0, "10:00", "12:30"),
        ]), default)).ShouldSucceed();

        saved.Intervals.Select(i => (i.DayOfWeek, i.Start, i.End)).ShouldBe(
        [
            (0, "10:00", "12:30"), (2, "09:00", "13:00"), (2, "15:00", "18:00"),
        ]);
        (await _app.StaffManagement.GetWorkingHoursAsync(f.A.Id, default)).ShouldSucceed().Intervals.Count.ShouldBe(3);
        (await _app.StaffManagement.GetWorkingHoursAsync(f.B.Id, default)).ShouldSucceed().Intervals.Count.ShouldBe(12); // untouched
    }

    [Fact]
    public async Task An_empty_interval_list_clears_the_schedule()
    {
        var f = await _app.SeedAsync();

        var saved = (await _app.StaffManagement.ReplaceWorkingHoursAsync(
            f.A.Id, new ReplaceWorkingHoursRequest([]), default)).ShouldSucceed();

        saved.Intervals.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1, "10:00", "09:00")] // end before start
    [InlineData(1, "10:00", "10:00")] // empty interval
    [InlineData(1, "10:07", "12:00")] // not on the 15-minute grid
    [InlineData(1, "10:00", "12:10")]
    [InlineData(7, "10:00", "12:00")] // day out of range
    [InlineData(1, "25:00", "26:00")] // unparsable
    [InlineData(1, "10:00", null)]
    public async Task Invalid_intervals_are_rejected(int day, string start, string? end)
    {
        var f = await _app.SeedAsync();

        var result = await _app.StaffManagement.ReplaceWorkingHoursAsync(
            f.A.Id, new ReplaceWorkingHoursRequest([new WorkingIntervalRequest(day, start, end)]), default);

        result.ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Overlapping_intervals_and_more_than_four_per_day_are_rejected()
    {
        var f = await _app.SeedAsync();

        var overlap = await _app.StaffManagement.ReplaceWorkingHoursAsync(f.A.Id, new ReplaceWorkingHoursRequest(
            [new WorkingIntervalRequest(1, "10:00", "12:00"), new WorkingIntervalRequest(1, "11:45", "14:00")]), default);
        var touching = await _app.StaffManagement.ReplaceWorkingHoursAsync(f.A.Id, new ReplaceWorkingHoursRequest(
            [new WorkingIntervalRequest(1, "10:00", "12:00"), new WorkingIntervalRequest(1, "12:00", "14:00")]), default);
        var five = await _app.StaffManagement.ReplaceWorkingHoursAsync(f.A.Id, new ReplaceWorkingHoursRequest(
        [
            new WorkingIntervalRequest(1, "08:00", "09:00"), new WorkingIntervalRequest(1, "10:00", "11:00"),
            new WorkingIntervalRequest(1, "12:00", "13:00"), new WorkingIntervalRequest(1, "14:00", "15:00"),
            new WorkingIntervalRequest(1, "16:00", "17:00"),
        ]), default);

        overlap.ShouldFailWith("validation_failed");
        touching.ShouldSucceed();
        five.ShouldFailWith("validation_failed");
        (await _app.StaffManagement.GetWorkingHoursAsync(f.A.Id, default)).ShouldSucceed().Intervals.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Changing_working_hours_never_touches_existing_appointments()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id);

        (await _app.StaffManagement.ReplaceWorkingHoursAsync(f.A.Id, new ReplaceWorkingHoursRequest([]), default)).ShouldSucceed();

        _app.Store.Appointments.Single().Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    // ----- time off -----

    [Fact]
    public async Task Time_off_creation_reports_conflicting_appointments_without_cancelling_them()
    {
        var f = await _app.SeedAsync();
        var booked = await _app.BookOnlineAsync(f, MondayTen, f.A.Id);
        var other = await _app.BookOnlineAsync(f, MondayTen, f.B.Id, phone: "01099999999");

        var created = (await _app.StaffManagement.AddTimeOffAsync(f.A.Id, new CreateTimeOffRequest(
            new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3), "Holiday"), default)).ShouldSucceed();

        created.TimeOff.Reason.ShouldBe("Holiday");
        created.ConflictingAppointmentIds.ShouldBe([booked.Appointment.Id]);
        _app.Store.Appointments.ShouldAllBe(a => a.Status == AppointmentStatus.Confirmed);
        created.ConflictingAppointmentIds.ShouldNotContain(other.Appointment.Id);
        (await _app.StaffManagement.ListTimeOffAsync(f.A.Id, default)).ShouldSucceed().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Time_off_validation_and_deletion_are_tenant_scoped()
    {
        var f = await _app.SeedAsync();

        (await _app.StaffManagement.AddTimeOffAsync(f.A.Id, new CreateTimeOffRequest(
            new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 2), null), default)).ShouldFailWith("validation_failed");
        (await _app.StaffManagement.AddTimeOffAsync(f.A.Id, new CreateTimeOffRequest(null, null, null), default)).ShouldFailWith("validation_failed");

        var created = (await _app.StaffManagement.AddTimeOffAsync(f.A.Id, new CreateTimeOffRequest(
            new DateOnly(2026, 11, 8), new DateOnly(2026, 11, 8), null), default)).ShouldSucceed();

        var otherOwner = Guid.NewGuid();
        _app.Store.Add(Business.Create(otherOwner, "Other", "other-biz", null, null, null, "Africa/Cairo", _app.NowUtc));
        await _app.Store.SaveChangesAsync(default);
        var otherStaff = new Mawid.Application.Services.StaffManagementService(
            _app.Store, _app.Store, _app.Store, _app.Store,
            new Mawid.Application.Services.CurrentBusinessAccessor(new FakeCurrentUser { UserId = otherOwner }, _app.Store),
            _app.Notifications, _app.Time);
        (await otherStaff.DeleteTimeOffAsync(created.TimeOff.Id, default)).ShouldFailWith("not_found");
        (await otherStaff.ListTimeOffAsync(f.A.Id, default)).ShouldFailWith("not_found");

        (await _app.StaffManagement.DeleteTimeOffAsync(created.TimeOff.Id, default)).ShouldSucceed();
        (await _app.StaffManagement.ListTimeOffAsync(f.A.Id, default)).ShouldSucceed().ShouldBeEmpty();
    }

    // ----- dashboard -----

    [Fact]
    public async Task The_dashboard_summarises_status_revenue_and_groupings()
    {
        var f = await _app.SeedAsync();
        var first = await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.A.Id, phone: "01011111111");
        var second = await _app.BookOnlineAsync(f, Local("2026-11-02", "11:00"), f.B.Id, f.Colour, "01022222222");
        await _app.BookOnlineAsync(f, Local("2026-11-03", "10:00"), f.A.Id, phone: "01033333333");
        await _app.Booking.CancelPublicAsync(first.Appointment.Id, first.Appointment.ManageToken, default);
        _app.Time.SetUtcNow(new DateTimeOffset(Local("2026-11-02", "13:00"), TimeSpan.Zero));
        await _app.OwnerAppointments.CompleteAsync(second.Appointment.Id, null, default);

        var summary = (await _app.Dashboard.GetSummaryAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), default)).ShouldSucceed();

        summary.Totals.Confirmed.ShouldBe(1);
        summary.Totals.Completed.ShouldBe(1);
        summary.Totals.Cancelled.ShouldBe(1);
        summary.Totals.NoShow.ShouldBe(0);
        summary.RevenueCompleted.ShouldBe(400m);
        summary.Next7Days.ShouldBe(1);
        summary.UpcomingToday.ShouldBe(0);
        summary.ByService.Select(s => (s.Name, s.Count)).ShouldBe([("Haircut", 1), ("Colour", 1)], ignoreOrder: true);
        summary.ByStaff.Sum(s => s.Count).ShouldBe(2);
    }

    [Fact]
    public async Task The_dashboard_defaults_to_the_current_month_and_validates_the_range()
    {
        await _app.SeedAsync();

        var summary = (await _app.Dashboard.GetSummaryAsync(null, null, default)).ShouldSucceed();

        summary.From.ShouldBe(new DateOnly(2026, 11, 1));
        summary.To.ShouldBe(new DateOnly(2026, 11, 30));
        (await _app.Dashboard.GetSummaryAsync(new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 1), default)).ShouldFailWith("validation_failed");
        (await _app.Dashboard.GetSummaryAsync(new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 1), default)).ShouldFailWith("validation_failed");
    }
}
