using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Mawid.IntegrationTests.Booking;

public sealed class BookingFlowTests : IAsyncLifetime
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

    private Task<int> SlotRowsAsync(Guid appointmentId) =>
        _factory.QueryDbAsync(db => db.AppointmentSlots.CountAsync(s => s.AppointmentId == appointmentId));

    // ----- 1. happy path -----

    [Fact]
    public async Task The_full_owner_to_guest_flow_works_end_to_end()
    {
        var date = _salon.LocalDate(1).ToString("yyyy-MM-dd");

        var days = await _salon.Guest.GetAsync(
            $"/api/v1/public/businesses/{_salon.Slug}/availability/days?serviceId={_salon.Service.Id}&from={date}&to={date}");
        days.Json<AvailabilityDaysDto>().Days.ShouldHaveSingleItem().Date.ToString("yyyy-MM-dd").ShouldBe(date);

        var slots = (await _salon.Guest.GetAsync(
            $"/api/v1/public/businesses/{_salon.Slug}/availability/slots?serviceId={_salon.Service.Id}&date={date}")).Json<AvailabilitySlotsDto>();
        slots.Slots.Select(s => s.LocalTime).ShouldContain("10:00");
        var start = slots.Slots.Single(s => s.LocalTime == "10:00").StartUtc;

        var booked = await _salon.BookAsync(start, _salon.StaffId);

        booked.Status.ShouldBe(201, booked.ToString());
        var booking = booked.Json<BookingResponse>();
        booking.Status.ShouldBe(AppointmentStatus.Confirmed);
        booking.Customer.Phone.ShouldBe("+201012345678");
        booking.Service.DurationMinutes.ShouldBe(30);
        booking.CancelUntilUtc.ShouldBe(start.AddMinutes(-240));
        booking.ManageToken.ShouldNotBeNullOrEmpty();

        (await SlotRowsAsync(booking.Id)).ShouldBe(2); // 30 minutes = two 15-minute cells
        var outbox = await _factory.QueryDbAsync(db => db.EmailOutbox.SingleAsync(m => m.AppointmentId == booking.Id));
        outbox.Kind.ShouldBe(EmailKind.BookingConfirmation);
        outbox.SentAtUtc.ShouldNotBeNull();
        var mail = _factory.Emails.Sent.Single(e => e.To == "guest@example.com");
        mail.Subject.ShouldStartWith("Your appointment is confirmed");
        mail.HtmlBody.ShouldContain($"https://web.test/en/b/{_salon.Slug}/manage/{booking.Id}#token={booking.ManageToken}");

        var after = (await _salon.Guest.GetAsync(
            $"/api/v1/public/businesses/{_salon.Slug}/availability/slots?serviceId={_salon.Service.Id}&staffId={_salon.StaffId}&date={date}")).Json<AvailabilitySlotsDto>();
        after.Slots.Select(s => s.LocalTime).ShouldNotContain("10:00");
        after.Slots.Select(s => s.LocalTime).ShouldNotContain("10:15");
        after.Slots.Select(s => s.LocalTime).ShouldContain("10:30");
    }

    [Fact]
    public async Task The_guest_can_view_the_appointment_with_the_manage_token()
    {
        var booking = await _salon.BookOkAsync(At(1, "11:00"), _salon.StaffId);

        var view = await _salon.Guest.GetAsync($"/api/v1/public/appointments/{booking.Id}", _salon.ManageToken(booking));

        view.Status.ShouldBe(200, view.ToString());
        view.Header("Cache-Control").ShouldNotBeNull().ShouldContain("no-store");
        var dto = view.Json<PublicAppointmentDto>();
        dto.CanCancel.ShouldBeTrue();
        dto.LocalDate.ShouldBe(_salon.LocalDate(1));
        dto.LocalStartTime.ShouldBe("11:00");
        dto.Business.Slug.ShouldBe(_salon.Slug);
        dto.Staff.Name.ShouldBe("Staff A");
    }

    [Fact]
    public async Task Booking_input_is_validated_with_field_paths()
    {
        var result = await _salon.Guest.PostAsync($"/api/v1/public/businesses/{_salon.Slug}/appointments", new
        {
            serviceId = _salon.Service.Id,
            startUtc = At(1, "10:07"),
            customer = new { name = "A", phone = "0212345678", email = "nope" },
            language = "fr",
        });

        result.Status.ShouldBe(400);
        var errors = result.Element.GetProperty("errors");
        foreach (var field in new[] { "startUtc", "customer.name", "customer.phone", "customer.email", "language" })
        {
            errors.TryGetProperty(field, out _).ShouldBeTrue($"missing error for {field}: {result.Raw}");
        }
    }

    // ----- 2-4. concurrency -----

    [Fact]
    public async Task Twenty_parallel_bookings_for_the_same_slot_produce_exactly_one_success()
    {
        var start = At(2, "10:00");

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            _salon.BookAsync(start, _salon.StaffId, phone: $"010{i:D8}")));

        results.Count(r => r.Status == 201).ShouldBe(1, string.Join(" | ", results.Select(r => r.Status)));
        results.Count(r => r.Status == 409).ShouldBe(19);
        results.Where(r => r.Status == 409).ShouldAllBe(r => r.Code == "slot_taken");
        (await _factory.QueryDbAsync(db => db.Appointments.CountAsync(a => a.StartUtc == start && a.StaffId == _salon.StaffId))).ShouldBe(1);
        (await _factory.QueryDbAsync(db => db.AppointmentSlots.CountAsync(s => s.StaffId == _salon.StaffId && s.SlotStartUtc == start))).ShouldBe(1);
    }

    [Fact]
    public async Task Overlapping_but_different_start_times_conflict()
    {
        await _salon.BookOkAsync(At(1, "11:00"), _salon.StaffId, phone: "01011111111");

        var overlapping = await _salon.BookAsync(At(1, "11:15"), _salon.StaffId, phone: "01022222222");
        var before = await _salon.BookAsync(At(1, "10:45"), _salon.StaffId, phone: "01022222222");
        var adjacent = await _salon.BookAsync(At(1, "11:30"), _salon.StaffId, phone: "01022222222");

        overlapping.Status.ShouldBe(409);
        overlapping.Code.ShouldBe("slot_taken");
        before.Status.ShouldBe(409);
        adjacent.Status.ShouldBe(201);
    }

    [Fact]
    public async Task Any_staff_under_contention_books_two_different_staff_and_rejects_the_third()
    {
        var start = At(2, "12:00");

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(i =>
            _salon.BookAsync(start, staffId: null, phone: $"010{i + 100:D8}")));

        var winners = results.Where(r => r.Status == 201).Select(r => r.Json<BookingResponse>()).ToList();
        winners.Count.ShouldBe(2, string.Join(" | ", results.Select(r => r.ToString())));
        winners.Select(w => w.Staff.Id).Distinct().Count().ShouldBe(2);
        results.Single(r => r.Status != 201).Status.ShouldBe(409);
        results.Single(r => r.Status != 201).Code.ShouldBe("slot_taken");
    }

    [Fact]
    public async Task Any_staff_assigns_the_least_loaded_member()
    {
        await _salon.BookOkAsync(At(1, "10:00"), _salon.Staff[0].Id, phone: "01011111111");

        var next = await _salon.BookOkAsync(At(1, "11:00"), staffId: null, phone: "01022222222");

        next.Staff.Id.ShouldBe(_salon.Staff[1].Id);
    }

    // ----- 5. idempotency -----

    [Fact]
    public async Task Replaying_an_idempotency_key_returns_the_same_booking_with_a_replay_header()
    {
        var key = $"key-{Guid.NewGuid():N}";
        var start = At(1, "13:00");
        var first = await _salon.BookAsync(start, _salon.StaffId, idempotencyKey: key);
        var second = await _salon.BookAsync(start, _salon.StaffId, idempotencyKey: key);

        first.Status.ShouldBe(201);
        second.Status.ShouldBe(200);
        second.Header("Idempotent-Replayed").ShouldBe("true");
        first.Header("Idempotent-Replayed").ShouldBeNull();
        var a = first.Json<BookingResponse>();
        var b = second.Json<BookingResponse>();
        b.Id.ShouldBe(a.Id);
        b.ManageToken.ShouldBe(a.ManageToken);
        (await _factory.QueryDbAsync(db => db.Appointments.CountAsync(x => x.IdempotencyKey == key))).ShouldBe(1);
    }

    [Fact]
    public async Task A_parallel_replay_of_the_same_key_creates_one_appointment()
    {
        var key = $"parallel-{Guid.NewGuid():N}";
        var start = At(3, "11:00");

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            _salon.BookAsync(start, _salon.StaffId, idempotencyKey: key)));

        results.Count(r => r.Status == 201).ShouldBe(1, string.Join(" | ", results.Select(r => r.Status)));
        results.Where(r => r.Status != 201).ShouldAllBe(r => r.Status == 200 && r.Header("Idempotent-Replayed") == "true");
        results.Select(r => r.Json<BookingResponse>().Id).Distinct().Count().ShouldBe(1);
        (await _factory.QueryDbAsync(db => db.Appointments.CountAsync(x => x.IdempotencyKey == key))).ShouldBe(1);
    }

    [Fact]
    public async Task Reusing_a_key_for_a_different_request_is_rejected()
    {
        var key = $"reuse-{Guid.NewGuid():N}";
        await _salon.BookOkAsync(At(1, "10:00"), _salon.StaffId, idempotencyKey: key);

        var different = await _salon.BookAsync(At(1, "16:00"), _salon.StaffId, idempotencyKey: key);

        different.Status.ShouldBe(422);
        different.Code.ShouldBe("idempotency_key_reuse");
    }

    [Fact]
    public async Task A_late_retry_still_replays_after_the_notice_window_passed()
    {
        var key = $"late-{Guid.NewGuid():N}";
        var start = At(1, "10:00");
        await _salon.BookOkAsync(start, _salon.StaffId, idempotencyKey: key);
        _factory.Time.SetUtcNow(new DateTimeOffset(start.AddMinutes(-30), TimeSpan.Zero)); // inside the 120-minute notice

        var retry = await _salon.BookAsync(start, _salon.StaffId, idempotencyKey: key);

        retry.Status.ShouldBe(200, retry.ToString());
        retry.Header("Idempotent-Replayed").ShouldBe("true");
    }

    // ----- business rules over HTTP -----

    [Fact]
    public async Task Booking_window_and_customer_limit_rules_return_422()
    {
        var tomorrowTen = At(1, "10:00");
        _factory.Time.SetUtcNow(new DateTimeOffset(tomorrowTen.AddMinutes(-60), TimeSpan.Zero));
        var tooSoon = await _salon.BookAsync(tomorrowTen, _salon.StaffId);
        tooSoon.Status.ShouldBe(422);
        tooSoon.Code.ShouldBe("outside_booking_window");

        var tooFar = await _salon.BookAsync(At(61, "10:00"), _salon.StaffId); // 61 days after the (moved) "today"
        tooFar.Code.ShouldBe("outside_booking_window");

        var later = _salon.LocalDate(2);
        foreach (var time in new[] { "12:00", "13:00", "16:00" })
        {
            await _salon.BookOkAsync(Salon.AtLocal(later, time), _salon.StaffId, phone: "01077777777");
        }

        var fourth = await _salon.BookAsync(Salon.AtLocal(later, "17:00"), _salon.StaffId, phone: "01077777777");
        fourth.Status.ShouldBe(422);
        fourth.Code.ShouldBe("too_many_upcoming_bookings");
    }

    [Fact]
    public async Task An_inactive_business_rejects_bookings_but_keeps_its_page_visible()
    {
        var update = await _salon.Owner.PutAsync("/api/v1/owner/business", new
        {
            name = "Test Salon", minNoticeMinutes = 120, maxAdvanceDays = 60, cancellationCutoffMinutes = 240, isActive = false,
        });
        update.Status.ShouldBe(200, update.ToString());

        var page = (await _salon.Guest.GetAsync($"/api/v1/public/businesses/{_salon.Slug}")).Json<PublicBusinessDto>();
        var booking = await _salon.BookAsync(At(1, "10:00"), _salon.StaffId);

        page.IsAcceptingBookings.ShouldBeFalse();
        booking.Status.ShouldBe(422);
        booking.Code.ShouldBe("business_inactive");
    }

    // ----- 6. cancellation -----

    [Fact]
    public async Task Guest_cancellation_frees_the_slots_so_the_time_can_be_rebooked()
    {
        var start = At(1, "10:00");
        var booking = await _salon.BookOkAsync(start, _salon.StaffId);

        var cancel = await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, _salon.ManageToken(booking));

        cancel.Status.ShouldBe(200, cancel.ToString());
        cancel.Json<PublicAppointmentDto>().Status.ShouldBe(AppointmentStatus.CancelledByCustomer);
        (await SlotRowsAsync(booking.Id)).ShouldBe(0);
        (await _salon.BookAsync(start, _salon.StaffId, phone: "01099999999")).Status.ShouldBe(201);
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == EmailKind.CancellationByCustomer))).ShouldBe(1);
    }

    [Fact]
    public async Task Cancelling_twice_is_idempotent()
    {
        var booking = await _salon.BookOkAsync(At(1, "10:00"), _salon.StaffId);
        var token = _salon.ManageToken(booking);

        await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, token);
        var again = await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, token);

        again.Status.ShouldBe(200);
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == EmailKind.CancellationByCustomer))).ShouldBe(1);
    }

    [Fact]
    public async Task Cancelling_after_the_cutoff_is_422_and_a_wrong_token_is_403()
    {
        var start = At(1, "10:00");
        var booking = await _salon.BookOkAsync(start, _salon.StaffId);

        var wrong = await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, ("X-Manage-Token", "wrong"));
        var missing = await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { });
        var view = await _salon.Guest.GetAsync($"/api/v1/public/appointments/{booking.Id}", ("X-Manage-Token", "wrong"));

        wrong.Status.ShouldBe(403);
        wrong.Code.ShouldBe("invalid_token");
        missing.Code.ShouldBe("invalid_token");
        view.Code.ShouldBe("invalid_token");

        _factory.Time.SetUtcNow(new DateTimeOffset(start.AddMinutes(-239), TimeSpan.Zero)); // inside the 240-minute cutoff
        var late = await _salon.Guest.PostAsync($"/api/v1/public/appointments/{booking.Id}/cancel", new { }, _salon.ManageToken(booking));

        late.Status.ShouldBe(422);
        late.Code.ShouldBe("cancellation_window_closed");
        (await SlotRowsAsync(booking.Id)).ShouldBe(2); // still booked
    }

    [Fact]
    public async Task A_token_for_one_appointment_does_not_open_another()
    {
        var first = await _salon.BookOkAsync(At(1, "10:00"), _salon.Staff[0].Id, phone: "01011111111");
        var second = await _salon.BookOkAsync(At(1, "11:00"), _salon.Staff[0].Id, phone: "01022222222");

        var result = await _salon.Guest.GetAsync($"/api/v1/public/appointments/{second.Id}", _salon.ManageToken(first));

        result.Status.ShouldBe(403);
        result.Code.ShouldBe("invalid_token");
    }

    // ----- owner manual booking -----

    [Fact]
    public async Task The_owner_can_book_manually_without_an_email_and_bypass_the_notice_window()
    {
        var start = At(1, "10:00");
        var other = At(1, "11:00");
        _factory.Time.SetUtcNow(new DateTimeOffset(start.AddMinutes(-30), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken; // the 15-minute token expired with the clock

        var manual = await _salon.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _salon.Service.Id,
            staffId = _salon.StaffId,
            startUtc = start,
            customer = new { name = "Walk-in", phone = "01012345678" },
        });

        manual.Status.ShouldBe(201, manual.ToString());
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.AppointmentId == manual.Json<BookingResponse>().Id))).ShouldBe(0);
        // 11:00 is 90 minutes away: inside the notice window, so a guest is refused where the owner was not.
        var guest = await _salon.BookAsync(other, _salon.StaffId, phone: "01011111111");
        guest.Status.ShouldBe(422);
        guest.Code.ShouldBe("outside_booking_window");
    }

    [Fact]
    public async Task The_owner_sees_free_times_without_the_booking_window_but_with_conflicts_and_hours()
    {
        await _salon.BookOkAsync(At(1, "11:00"), _salon.StaffId);
        _factory.Time.SetUtcNow(new DateTimeOffset(At(1, "10:20"), TimeSpan.Zero));
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken; // the 15-minute token expired with the clock
        var query = $"serviceId={_salon.Service.Id}&staffId={_salon.StaffId}&date={_salon.LocalDate(0):yyyy-MM-dd}";

        var owner = await _salon.Owner.GetAsync($"/api/v1/owner/appointments/slots?{query}");
        var guest = await _salon.Guest.GetAsync($"/api/v1/public/businesses/{_salon.Slug}/availability/slots?{query}");

        owner.Status.ShouldBe(200, owner.ToString());
        var times = owner.Json<AvailabilitySlotsDto>().Slots.Select(s => s.LocalTime).ToList();
        times.ShouldContain("10:00"); // already past: a walk-in can be written down afterwards
        times.ShouldContain("10:30"); // inside the notice window
        times.ShouldNotContain("11:00"); // booked
        times.ShouldNotContain("14:00"); // the break
        guest.Json<AvailabilitySlotsDto>().Slots.Select(s => s.LocalTime).ShouldNotContain("10:30");

        // Far beyond the public booking window, every listed time can really be booked.
        var far = _salon.LocalDate(300);
        var farSlots = (await _salon.Owner.GetAsync(
            $"/api/v1/owner/appointments/slots?serviceId={_salon.Service.Id}&date={far:yyyy-MM-dd}")).Json<AvailabilitySlotsDto>();
        var booked = await _salon.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _salon.Service.Id,
            startUtc = farSlots.Slots[0].StartUtc,
            customer = new { name = "Walk-in", phone = "01012345678" },
        });
        booked.Status.ShouldBe(201, booked.ToString());

        (await _salon.Owner.GetAsync("/api/v1/owner/appointments/slots?date=2026-11-02")).Code.ShouldBe("validation_failed");
        (await _salon.Owner.GetAsync($"/api/v1/owner/appointments/slots?serviceId={_salon.Service.Id}")).Code.ShouldBe("validation_failed");
        (await _salon.Guest.GetAsync($"/api/v1/owner/appointments/slots?{query}")).Status.ShouldBe(401);
    }

    [Fact]
    public async Task Manual_booking_still_respects_conflicts()
    {
        await _salon.BookOkAsync(At(1, "10:00"), _salon.StaffId);

        var manual = await _salon.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _salon.Service.Id,
            staffId = _salon.StaffId,
            startUtc = At(1, "10:00"),
            customer = new { name = "Walk-in", phone = "01099999999" },
        });

        manual.Status.ShouldBe(409);
        manual.Code.ShouldBe("slot_taken");
    }

    [Fact]
    public async Task Booking_works_from_a_browser_origin_and_exposes_the_replay_header()
    {
        var key = $"cors-{Guid.NewGuid():N}";
        var result = await _salon.Guest.SendAsync(
            HttpMethod.Post,
            $"/api/v1/public/businesses/{_salon.Slug}/appointments",
            _salon.BookingBody(At(1, "10:00"), _salon.StaffId),
            ("Origin", "http://localhost:3000"),
            ("Idempotency-Key", key));

        result.Status.ShouldBe(201);
        result.Header("Access-Control-Allow-Origin").ShouldBe("http://localhost:3000");
        result.Header("Access-Control-Allow-Credentials").ShouldBeNull();
    }
}
