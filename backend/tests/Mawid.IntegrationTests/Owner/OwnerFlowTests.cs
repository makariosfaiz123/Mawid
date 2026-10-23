using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.IntegrationTests.Support;

namespace Mawid.IntegrationTests.Owner;

public sealed class OwnerFlowTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Salon _salon = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync(start: ApiFactory.SundayMorning);
        _salon = await Scenario.CreateSalonAsync(_factory, staffCount: 2);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private DateTime At(int daysAhead, string time) => Salon.AtLocal(_salon.LocalDate(daysAhead), time);

    [Fact]
    public async Task Owner_endpoints_require_the_owner_role()
    {
        var anonymous = _factory.CreateApiClient();

        foreach (var path in new[] { "/api/v1/owner/business", "/api/v1/owner/services", "/api/v1/owner/staff", "/api/v1/owner/appointments?from=2026-11-01&to=2026-11-02", "/api/v1/owner/dashboard/summary" })
        {
            var result = await anonymous.GetAsync(path);
            result.Status.ShouldBe(401, path);
            result.Code.ShouldBe("unauthorized");
        }
    }

    [Fact]
    public async Task An_owner_without_a_business_is_forbidden_until_onboarding()
    {
        var (client, _, _) = await Scenario.RegisterOwnerAsync(_factory);

        var me = (await client.GetAsync("/api/v1/auth/me")).Json<MeResponse>();
        var business = await client.GetAsync("/api/v1/owner/business");
        var services = await client.GetAsync("/api/v1/owner/services");

        me.HasBusiness.ShouldBeFalse();
        me.Business.ShouldBeNull();
        business.Status.ShouldBe(403);
        business.Code.ShouldBe("forbidden");
        services.Code.ShouldBe("forbidden");
    }

    [Fact]
    public async Task Business_creation_enforces_one_business_unique_slug_and_reserved_words()
    {
        var (client, _, _) = await Scenario.RegisterOwnerAsync(_factory);

        var reserved = await client.PostAsync("/api/v1/owner/business", new { name = "Reserved", slug = "dashboard" });
        var taken = await client.PostAsync("/api/v1/owner/business", new { name = "Copy", slug = _salon.Slug });
        var badZone = await client.PostAsync("/api/v1/owner/business", new { name = "Zone", slug = $"zone-{Scenario.UniqueSuffix()}", timeZoneId = "Mars/Olympus" });
        var ok = await client.PostAsync("/api/v1/owner/business", new { name = "Mine", slug = $"mine-{Scenario.UniqueSuffix()}", timeZoneId = "Europe/Berlin" });
        var second = await client.PostAsync("/api/v1/owner/business", new { name = "Second", slug = $"second-{Scenario.UniqueSuffix()}" });

        reserved.Code.ShouldBe("validation_failed");
        taken.Status.ShouldBe(409);
        taken.Code.ShouldBe("slug_taken");
        badZone.Code.ShouldBe("validation_failed");
        ok.Status.ShouldBe(201);
        ok.Json<BusinessDto>().TimeZoneId.ShouldBe("Europe/Berlin");
        second.Status.ShouldBe(409);
        second.Code.ShouldBe("business_already_exists");
    }

    [Fact]
    public async Task Business_updates_change_rules_but_never_the_slug_or_time_zone()
    {
        var before = (await _salon.Owner.GetAsync("/api/v1/owner/business")).Json<BusinessDto>();

        var update = await _salon.Owner.PutAsync("/api/v1/owner/business", new
        {
            name = "Renamed", description = "New", phone = "+20100", address = "Alex",
            minNoticeMinutes = 30, maxAdvanceDays = 14, cancellationCutoffMinutes = 60, isActive = true,
            slug = "hijacked", timeZoneId = "Asia/Tokyo", // ignored: immutable
        });

        update.Status.ShouldBe(200, update.ToString());
        var after = update.Json<BusinessDto>();
        after.Name.ShouldBe("Renamed");
        after.MinNoticeMinutes.ShouldBe(30);
        after.Slug.ShouldBe(before.Slug);
        after.TimeZoneId.ShouldBe(before.TimeZoneId);

        (await _salon.Owner.PutAsync("/api/v1/owner/business", new { name = "X" })).Code.ShouldBe("validation_failed"); // missing numbers
        (await _salon.Owner.PutAsync("/api/v1/owner/business", new
        {
            name = "Renamed", minNoticeMinutes = 30, maxAdvanceDays = 200, cancellationCutoffMinutes = 60, isActive = true,
        })).Code.ShouldBe("validation_failed");
    }

    [Fact]
    public async Task Service_crud_validates_input_and_archives_instead_of_deleting()
    {
        var created = await _salon.Owner.PostAsync("/api/v1/owner/services", new { name = "Massage", durationMinutes = 60, price = 250.5 });
        created.Status.ShouldBe(201, created.ToString());
        var service = created.Json<ServiceDto>();
        service.Price.ShouldBe(250.5m);
        service.IsActive.ShouldBeTrue();

        (await _salon.Owner.PostAsync("/api/v1/owner/services", new { name = "Bad", durationMinutes = 20, price = 10 })).Code.ShouldBe("validation_failed");
        (await _salon.Owner.PostAsync("/api/v1/owner/services", new { name = "Bad", durationMinutes = 30 })).Code.ShouldBe("validation_failed"); // price missing
        (await _salon.Owner.PostAsync("/api/v1/owner/services", new { name = "Bad", durationMinutes = 30, price = -1 })).Code.ShouldBe("validation_failed");

        var updated = await _salon.Owner.PutAsync($"/api/v1/owner/services/{service.Id}", new { name = "Deep massage", durationMinutes = 90, price = 300 });
        updated.Json<ServiceDto>().DurationMinutes.ShouldBe(90);

        (await _salon.Owner.DeleteAsync($"/api/v1/owner/services/{service.Id}")).Status.ShouldBe(204);
        var list = (await _salon.Owner.GetAsync("/api/v1/owner/services")).Json<List<ServiceDto>>();
        list.Single(s => s.Id == service.Id).IsActive.ShouldBeFalse(); // archived, still listed

        var publicPage = (await _salon.Guest.GetAsync($"/api/v1/public/businesses/{_salon.Slug}")).Json<PublicBusinessDto>();
        publicPage.Services.ShouldNotContain(s => s.Id == service.Id);

        var reactivated = await _salon.Owner.PutAsync($"/api/v1/owner/services/{service.Id}", new { name = "Deep massage", durationMinutes = 90, price = 300, isActive = true });
        reactivated.Json<ServiceDto>().IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Services_and_staff_with_upcoming_bookings_cannot_be_archived()
    {
        var booking = await _salon.BookOkAsync(At(1, "10:00"), _salon.Staff[0].Id);

        var service = await _salon.Owner.DeleteAsync($"/api/v1/owner/services/{_salon.Service.Id}");
        var staff = await _salon.Owner.DeleteAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}");
        var viaPut = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}", new { name = "Staff A", isActive = false });

        service.Status.ShouldBe(422);
        service.Code.ShouldBe("has_upcoming_appointments");
        staff.Code.ShouldBe("has_upcoming_appointments");
        viaPut.Code.ShouldBe("has_upcoming_appointments");
        (await _salon.Owner.DeleteAsync($"/api/v1/owner/staff/{_salon.Staff[1].Id}")).Status.ShouldBe(204); // no bookings: fine

        await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, _salon.ManageToken(booking));
        (await _salon.Owner.DeleteAsync($"/api/v1/owner/services/{_salon.Service.Id}")).Status.ShouldBe(204);
    }

    [Fact]
    public async Task Staff_crud_service_assignment_and_working_hours()
    {
        var created = await _salon.Owner.PostAsync("/api/v1/owner/staff", new { name = "Karim", phone = "0100" });
        created.Status.ShouldBe(201);
        var staff = created.Json<StaffDto>();

        var assigned = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{staff.Id}/services", new { serviceIds = new[] { _salon.Service.Id } });
        assigned.Json<StaffDto>().ServiceIds.ShouldBe([_salon.Service.Id]);

        var hours = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{staff.Id}/working-hours", new
        {
            intervals = new[]
            {
                new { dayOfWeek = 1, start = "09:00", end = "13:00" },
                new { dayOfWeek = 1, start = "14:00", end = "18:00" },
                new { dayOfWeek = 3, start = "10:00", end = "12:00" },
            },
        });
        hours.Status.ShouldBe(200, hours.ToString());
        hours.Json<WorkingHoursDto>().Intervals.Count.ShouldBe(3);
        (await _salon.Owner.GetAsync($"/api/v1/owner/staff/{staff.Id}/working-hours")).Json<WorkingHoursDto>().Intervals.Count.ShouldBe(3);

        var overlap = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{staff.Id}/working-hours", new
        {
            intervals = new[] { new { dayOfWeek = 1, start = "09:00", end = "13:00" }, new { dayOfWeek = 1, start = "12:00", end = "15:00" } },
        });
        var missingDay = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{staff.Id}/working-hours", new
        {
            intervals = new[] { new { start = "09:00", end = "13:00" } },
        });
        overlap.Code.ShouldBe("validation_failed");
        missingDay.Code.ShouldBe("validation_failed");
        (await _salon.Owner.GetAsync($"/api/v1/owner/staff/{staff.Id}/working-hours")).Json<WorkingHoursDto>().Intervals.Count.ShouldBe(3); // unchanged

        var cleared = await _salon.Owner.PutAsync($"/api/v1/owner/staff/{staff.Id}/working-hours", new { intervals = Array.Empty<object>() });
        cleared.Json<WorkingHoursDto>().Intervals.ShouldBeEmpty();
    }

    [Fact]
    public async Task Time_off_reports_conflicting_appointments_blocks_the_days_and_can_be_removed()
    {
        var booking = await _salon.BookOkAsync(At(2, "10:00"), _salon.Staff[0].Id);
        var day = _salon.LocalDate(2).ToString("yyyy-MM-dd");

        var created = await _salon.Owner.PostAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off", new { startDate = day, endDate = day, reason = "Holiday" });

        created.Status.ShouldBe(201, created.ToString());
        var dto = created.Json<TimeOffCreatedDto>();
        dto.ConflictingAppointmentIds.ShouldBe([booking.Id]);
        (await _salon.Guest.GetAsync($"/api/v1/public/appointments/{booking.Id}", _salon.ManageToken(booking)))
            .Json<PublicAppointmentDto>().Status.ShouldBe(AppointmentStatus.Confirmed); // never cancelled automatically

        var slots = (await _salon.Guest.GetAsync(
            $"/api/v1/public/businesses/{_salon.Slug}/availability/slots?serviceId={_salon.Service.Id}&staffId={_salon.Staff[0].Id}&date={day}")).Json<AvailabilitySlotsDto>();
        slots.Slots.ShouldBeEmpty();
        (await _salon.BookAsync(At(2, "11:00"), _salon.Staff[0].Id, phone: "01099999999")).Code.ShouldBe("slot_taken");

        (await _salon.Owner.GetAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off")).Json<List<TimeOffDto>>().ShouldHaveSingleItem();
        (await _salon.Owner.DeleteAsync($"/api/v1/owner/time-off/{dto.TimeOff.Id}")).Status.ShouldBe(204);
        (await _salon.BookAsync(At(2, "11:00"), _salon.Staff[0].Id, phone: "01099999999")).Status.ShouldBe(201);

        (await _salon.Owner.PostAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off", new { startDate = "2026-11-10", endDate = "2026-11-09" })).Code.ShouldBe("validation_failed");
        (await _salon.Owner.PostAsync($"/api/v1/owner/staff/{_salon.Staff[0].Id}/time-off", new { reason = "no dates" })).Code.ShouldBe("validation_failed");
    }

    [Fact]
    public async Task The_owner_lists_filters_and_transitions_appointments()
    {
        var first = await _salon.BookOkAsync(At(1, "10:00"), _salon.Staff[0].Id, phone: "01011111111");
        var second = await _salon.BookOkAsync(At(1, "11:00"), _salon.Staff[1].Id, phone: "01022222222");
        var date = _salon.LocalDate(1).ToString("yyyy-MM-dd");

        var all = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}")).Json<PagedResult<OwnerAppointmentDto>>();
        all.TotalCount.ShouldBe(2);
        all.Items.Select(i => i.LocalStartTime).ShouldBe(["10:00", "11:00"]);
        all.Items[0].Customer.Phone.ShouldBe("+201011111111");
        all.Items[0].RowVersion.ShouldNotBeNullOrEmpty();
        all.Items[0].Staff.Name.ShouldBe("Staff A");

        var byStaff = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&staffId={_salon.Staff[1].Id}")).Json<PagedResult<OwnerAppointmentDto>>();
        byStaff.Items.ShouldHaveSingleItem().Id.ShouldBe(second.Id);

        var paged = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&page=2&pageSize=1")).Json<PagedResult<OwnerAppointmentDto>>();
        paged.Items.ShouldHaveSingleItem().Id.ShouldBe(second.Id);
        paged.TotalCount.ShouldBe(2);

        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&pageSize=101")).Code.ShouldBe("validation_failed");
        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from=2026-01-01&to=2026-06-01")).Code.ShouldBe("validation_failed"); // > 92 days
        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&status=Bogus")).Code.ShouldBe("validation_failed");

        // Cancel with a reason; the customer email carries it.
        var cancel = await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{first.Id}/cancel", new { reason = "Stylist is ill" });
        cancel.Status.ShouldBe(200, cancel.ToString());
        cancel.Json<OwnerAppointmentDto>().Status.ShouldBe(AppointmentStatus.CancelledByOwner);
        _factory.Emails.Sent.ShouldContain(e => e.Subject.StartsWith("Your appointment was cancelled by", StringComparison.Ordinal) && e.HtmlBody.Contains("Stylist is ill"));
        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments?from={date}&to={date}&status=CancelledByOwner")).Json<PagedResult<OwnerAppointmentDto>>().TotalCount.ShouldBe(1);

        // Complete is only possible once the appointment has started.
        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{second.Id}/complete")).Code.ShouldBe("invalid_status_transition");
        _factory.Time.SetUtcNow(new DateTimeOffset(second.StartUtc.AddMinutes(5), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken;
        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{second.Id}/complete")).Json<OwnerAppointmentDto>().Status.ShouldBe(AppointmentStatus.Completed);
        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{second.Id}/no-show")).Code.ShouldBe("invalid_status_transition");

        var detail = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments/{second.Id}")).Json<OwnerAppointmentDto>();
        detail.Status.ShouldBe(AppointmentStatus.Completed);
    }

    [Fact]
    public async Task A_stale_row_version_is_a_409_concurrency_conflict()
    {
        // Booked now for Wednesday, so a reminder becomes due on Tuesday and the jobs run updates the row.
        var booking = await _salon.BookOkAsync(At(3, "10:00"), _salon.Staff[0].Id);
        _factory.Time.SetUtcNow(new DateTimeOffset(booking.StartUtc.AddHours(-20), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken;
        var seen = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments/{booking.Id}")).Json<OwnerAppointmentDto>();

        (await _factory.RunJobsAsync()).Json<Mawid.Application.Services.JobRunResult>().RemindersQueued.ShouldBe(1); // bumps RowVersion

        var stale = await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{booking.Id}/cancel", new { rowVersion = seen.RowVersion });
        stale.Status.ShouldBe(409, stale.ToString());
        stale.Code.ShouldBe("concurrency_conflict");
        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments/{booking.Id}")).Json<OwnerAppointmentDto>().Status.ShouldBe(AppointmentStatus.Confirmed);

        var current = (await _salon.Owner.GetAsync($"/api/v1/owner/appointments/{booking.Id}")).Json<OwnerAppointmentDto>();
        var retried = await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{booking.Id}/cancel", new { rowVersion = current.RowVersion });
        retried.Status.ShouldBe(200, retried.ToString());
    }

    [Fact]
    public async Task The_dashboard_counts_statuses_and_completed_revenue()
    {
        var done = await _salon.BookOkAsync(At(1, "10:00"), _salon.Staff[0].Id, phone: "01011111111");
        var cancelled = await _salon.BookOkAsync(At(1, "11:00"), _salon.Staff[0].Id, phone: "01022222222");
        await _salon.BookOkAsync(At(2, "10:00"), _salon.Staff[1].Id, phone: "01033333333");
        await _salon.Guest.PostAsync($"/api/v1/public/appointments/{cancelled.Id}/cancel", new { }, _salon.ManageToken(cancelled));
        _factory.Time.SetUtcNow(new DateTimeOffset(done.StartUtc.AddMinutes(30), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken;
        await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{done.Id}/complete");

        var summary = (await _salon.Owner.GetAsync("/api/v1/owner/dashboard/summary")).Json<DashboardSummaryDto>();

        summary.Totals.Completed.ShouldBe(1);
        summary.Totals.Cancelled.ShouldBe(1);
        summary.Totals.Confirmed.ShouldBe(1);
        summary.RevenueCompleted.ShouldBe(150m);
        summary.Next7Days.ShouldBe(1);
        summary.ByService.Single().Count.ShouldBe(2);
        summary.ByStaff.Sum(s => s.Count).ShouldBe(2);
        (await _salon.Owner.GetAsync("/api/v1/owner/dashboard/summary?from=2026-01-01&to=2026-12-31")).Code.ShouldBe("validation_failed");
    }
}
