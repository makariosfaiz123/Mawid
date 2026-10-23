using Mawid.Application.Abstractions;
using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.ValueObjects;
using Mawid.UnitTests.Support;
using NSubstitute;
using static Mawid.UnitTests.Support.TestApp;

namespace Mawid.UnitTests.Application;

public sealed class BookingServiceTests
{
    private readonly TestApp _app = new();

    private static readonly DateTime MondayTen = Local("2026-11-02", "10:00");

    [Fact]
    public async Task A_valid_online_booking_writes_appointment_slots_and_outbox_and_notifies()
    {
        var f = await _app.SeedAsync();

        var outcome = await _app.BookOnlineAsync(f, MondayTen, f.A.Id, phone: "0101 234 5678");

        outcome.Replayed.ShouldBeFalse();
        outcome.Appointment.Status.ShouldBe(AppointmentStatus.Confirmed);
        outcome.Appointment.Customer.Phone.ShouldBe("+201012345678");
        outcome.Appointment.EndUtc.ShouldBe(MondayTen.AddMinutes(30));
        outcome.Appointment.CancelUntilUtc.ShouldBe(MondayTen.AddMinutes(-240));
        _app.Tokens.Verify(outcome.Appointment.Id, outcome.Appointment.ManageToken).ShouldBeTrue();

        var stored = _app.Store.Appointments.ShouldHaveSingleItem();
        stored.Slots.Select(s => s.SlotStartUtc).ShouldBe([MondayTen, MondayTen.AddMinutes(15)]);
        stored.Slots.ShouldAllBe(s => s.StaffId == f.A.Id);

        var mail = _app.Store.Outbox.ShouldHaveSingleItem();
        mail.Kind.ShouldBe(EmailKind.BookingConfirmation);
        mail.ToEmail.ShouldBe("guest@example.com");
        mail.AppointmentId.ShouldBe(stored.Id);
        _app.Renderer.Rendered.Single().ManageUrl.ShouldBe(
            $"https://web.test/en/b/{BusinessSlug}/manage/{stored.Id}#token={outcome.Appointment.ManageToken}");

        await _app.Notifier.Received(1).SlotsChangedAsync(
            BusinessSlug, new DateOnly(2026, 11, 2), f.A.Id, Arg.Any<CancellationToken>());
        await _app.Notifier.Received(1).AppointmentCreatedAsync(
            f.Business.Id, Arg.Is<AppointmentEventPayload>(p => p.Id == stored.Id), Arg.Any<CancellationToken>());
        await _app.Dispatcher.Received(1).TryDispatchAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(mail.Id)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_failing_realtime_push_never_fails_the_booking()
    {
        var f = await _app.SeedAsync();
        _app.Notifier.SlotsChangedAsync(default!, default, default, default)
            .ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("hub down")));

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default);

        result.ShouldSucceed();
        _app.Store.Appointments.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Validation_errors_use_camelCase_field_paths()
    {
        var f = await _app.SeedAsync();
        var bad = new CreateAppointmentRequest(
            f.Haircut.Id, null, MondayTen.AddMinutes(7), new CustomerRequest("A", "0212345678", "not-an-email"), "fr", null);

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, bad, null, default);

        result.ShouldFailWith("validation_failed");
        var errors = result.Error!.Errors!;
        errors.Keys.ShouldContain("startUtc");
        errors.Keys.ShouldContain("customer.name");
        errors.Keys.ShouldContain("customer.phone");
        errors.Keys.ShouldContain("customer.email");
        errors.Keys.ShouldContain("language");
        errors["customer.phone"].ShouldContain("Enter a valid Egyptian mobile number.");
    }

    [Fact]
    public async Task Email_is_required_online_but_optional_for_manual_bookings()
    {
        var f = await _app.SeedAsync();

        var online = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen, f.A.Id, email: null), null, default);
        var manual = await _app.Booking.CreateManualAsync(Request(f, MondayTen, f.A.Id, email: null), null, default);

        online.ShouldFailWith("validation_failed");
        manual.ShouldSucceed();
        _app.Store.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_or_malformed_slug_is_not_found()
    {
        var f = await _app.SeedAsync();

        (await _app.Booking.CreatePublicAsync("nope-nope", Request(f, MondayTen), null, default)).ShouldFailWith("not_found");
        (await _app.Booking.CreatePublicAsync("BAD SLUG", Request(f, MondayTen), null, default)).ShouldFailWith("not_found");
    }

    [Fact]
    public async Task Min_notice_blocks_online_bookings_but_not_manual_ones()
    {
        var f = await _app.SeedAsync();
        _app.Time.SetUtcNow(new DateTimeOffset(Local("2026-11-02", "09:00"), TimeSpan.Zero)); // 10:00 is only 60 min away

        var online = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default);
        var manual = await _app.Booking.CreateManualAsync(Request(f, MondayTen, f.A.Id), null, default);

        online.ShouldFailWith("outside_booking_window");
        manual.ShouldSucceed();
    }

    [Fact]
    public async Task Min_notice_boundary_is_inclusive()
    {
        var f = await _app.SeedAsync();
        _app.Time.SetUtcNow(new DateTimeOffset(Local("2026-11-02", "08:00"), TimeSpan.Zero)); // exactly 120 min before 10:00

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default);

        result.ShouldSucceed();
    }

    [Fact]
    public async Task Max_advance_allows_day_60_and_rejects_day_61()
    {
        var f = await _app.SeedAsync();
        var day60 = Local("2026-12-31", "10:00"); // today (2026-11-01) + 60, a Thursday
        var day61 = Local("2027-01-01", "10:00");

        var ok = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, day60, f.A.Id), null, default);
        var tooFar = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, day61, f.A.Id), null, default);

        ok.ShouldSucceed();
        tooFar.ShouldFailWith("outside_booking_window");
    }

    [Fact]
    public async Task A_phone_may_hold_at_most_three_upcoming_confirmed_bookings_online()
    {
        var f = await _app.SeedAsync();
        foreach (var time in new[] { "10:00", "11:00", "12:00" })
        {
            await _app.BookOnlineAsync(f, Local("2026-11-02", time), f.A.Id);
        }

        var fourth = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, Local("2026-11-02", "13:00"), f.A.Id), null, default);
        var manual = await _app.Booking.CreateManualAsync(
            Request(f, Local("2026-11-02", "13:00"), f.A.Id), null, default);

        fourth.ShouldFailWith("too_many_upcoming_bookings");
        manual.ShouldSucceed();
    }

    [Fact]
    public async Task Cancelled_bookings_do_not_count_towards_the_customer_limit()
    {
        var f = await _app.SeedAsync();
        var first = await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.A.Id);
        await _app.BookOnlineAsync(f, Local("2026-11-02", "11:00"), f.A.Id);
        await _app.BookOnlineAsync(f, Local("2026-11-02", "12:00"), f.A.Id);
        (await _app.Booking.CancelPublicAsync(first.Appointment.Id, first.Appointment.ManageToken, default)).ShouldSucceed();

        var again = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, Local("2026-11-02", "13:00"), f.A.Id), null, default);

        again.ShouldSucceed();
    }

    [Fact]
    public async Task Any_staff_picks_the_least_loaded_member_with_ties_broken_by_sort_order()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.A.Id, phone: "01011111111");

        // A has 1 booking that day; B and C have 0 → tie → lower SortOrder wins (B = 1, C = 2).
        var second = await _app.BookOnlineAsync(f, Local("2026-11-02", "11:00"), phone: "01022222222");
        // Now A=1, B=1, C=0 → C.
        var third = await _app.BookOnlineAsync(f, Local("2026-11-02", "12:00"), phone: "01033333333");
        // Now all have 1 → tie → A (SortOrder 0).
        var fourth = await _app.BookOnlineAsync(f, Local("2026-11-02", "13:00"), phone: "01044444444");

        second.Appointment.Staff.Id.ShouldBe(f.B.Id);
        third.Appointment.Staff.Id.ShouldBe(f.C.Id);
        fourth.Appointment.Staff.Id.ShouldBe(f.A.Id);
    }

    [Fact]
    public async Task Any_staff_ties_with_equal_sort_order_fall_back_to_name()
    {
        var f = await _app.SeedAsync();
        f.A.Update("Zeinab", null, 0, true);
        f.B.Update("Adam", null, 0, true);

        var outcome = await _app.BookOnlineAsync(f, MondayTen);

        outcome.Appointment.Staff.Name.ShouldBe("Adam");
    }

    [Fact]
    public async Task Any_staff_only_considers_staff_offering_the_service()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id, f.Colour, phone: "01011111111");
        await _app.BookOnlineAsync(f, MondayTen, f.B.Id, f.Colour, phone: "01022222222");

        // C is free but does not offer Colour.
        var result = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen, null, f.Colour, "01033333333"), null, default);

        result.ShouldFailWith("slot_taken");
    }

    [Fact]
    public async Task The_same_slot_cannot_be_booked_twice_and_overlapping_starts_conflict()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id, phone: "01011111111");

        var same = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id, phone: "01022222222"), null, default);
        var overlap = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen.AddMinutes(15), f.A.Id, phone: "01022222222"), null, default);
        var adjacent = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen.AddMinutes(30), f.A.Id, phone: "01022222222"), null, default);

        same.ShouldFailWith("slot_taken");
        overlap.ShouldFailWith("slot_taken");
        adjacent.ShouldSucceed();
    }

    [Fact]
    public async Task Times_outside_working_hours_or_across_the_break_are_slot_taken()
    {
        var f = await _app.SeedAsync();

        var beforeOpening = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, Local("2026-11-02", "09:30"), f.A.Id), null, default);
        var acrossBreak = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, Local("2026-11-02", "13:45"), f.A.Id), null, default);
        var friday = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, Local("2026-11-06", "10:00"), f.A.Id), null, default);

        beforeOpening.ShouldFailWith("slot_taken");
        acrossBreak.ShouldFailWith("slot_taken");
        friday.ShouldFailWith("slot_taken");
    }

    [Fact]
    public async Task Time_off_blocks_the_day()
    {
        var f = await _app.SeedAsync();
        _app.Store.AddTimeOff(TimeOff.Create(f.A.Id, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 2), "leave"));
        await _app.Store.SaveChangesAsync(default);

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default);

        result.ShouldFailWith("slot_taken");
    }

    [Fact]
    public async Task Any_staff_falls_through_to_the_next_candidate_when_a_concurrent_booking_takes_the_first()
    {
        var f = await _app.SeedAsync();
        _app.Store.BeforeSave = () =>
        {
            _app.Store.BeforeSave = null;
            // A concurrent request books staff A at the same time right before our save.
            _app.Store.Appointments.Add(Appointment.Create(
                f.Business.Id, f.A.Id, f.Haircut, MondayTen, new CustomerInfo("Rival", "+201099999999", null),
                "en", null, AppointmentSource.Online, null, _app.NowUtc));
        };

        var outcome = await _app.BookOnlineAsync(f, MondayTen);

        outcome.Appointment.Staff.Id.ShouldBe(f.B.Id);
        _app.Store.Appointments.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_specific_staff_collision_at_save_time_is_slot_taken()
    {
        var f = await _app.SeedAsync();
        _app.Store.BeforeSave = () =>
        {
            _app.Store.BeforeSave = null;
            _app.Store.Appointments.Add(Appointment.Create(
                f.Business.Id, f.A.Id, f.Haircut, MondayTen, new CustomerInfo("Rival", "+201099999999", null),
                "en", null, AppointmentSource.Online, null, _app.NowUtc));
        };

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default);

        result.ShouldFailWith("slot_taken");
        _app.Store.Outbox.ShouldBeEmpty();
    }

    [Fact]
    public async Task Business_rule_failures_use_stable_codes()
    {
        var f = await _app.SeedAsync();
        var otherBusiness = Business.Create(Guid.NewGuid(), "Other", "other-biz", null, null, null, "Africa/Cairo", _app.NowUtc);
        var foreignStaff = Staff.Create(otherBusiness.Id, "Foreign", null, 0, _app.NowUtc);
        _app.Store.Add(otherBusiness);
        _app.Store.Add(foreignStaff);
        await _app.Store.SaveChangesAsync(default);

        (await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.C.Id, f.Colour), null, default))
            .ShouldFailWith("staff_not_offering_service");
        (await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, foreignStaff.Id), null, default))
            .ShouldFailWith("not_found");
        (await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen) with { ServiceId = Guid.NewGuid() }, null, default))
            .ShouldFailWith("not_found");

        f.Haircut.Update("Haircut", null, 30, 150m, null, false);
        (await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), null, default))
            .ShouldFailWith("not_found");

        f.Business.Update("Test Salon", null, null, null, 120, 60, 240, false);
        (await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id, f.Colour), null, default))
            .ShouldFailWith("business_inactive");
    }

    [Fact]
    public async Task Replaying_an_idempotency_key_returns_the_original_booking()
    {
        var f = await _app.SeedAsync();
        var first = await _app.BookOnlineAsync(f, MondayTen, f.A.Id, key: "key-1");

        var replay = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), "key-1", default);

        var outcome = replay.ShouldSucceed();
        outcome.Replayed.ShouldBeTrue();
        outcome.Appointment.Id.ShouldBe(first.Appointment.Id);
        outcome.Appointment.ManageToken.ShouldBe(first.Appointment.ManageToken);
        _app.Store.Appointments.Count.ShouldBe(1);
        _app.Store.Outbox.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_late_retry_still_replays_even_after_the_notice_window_has_passed()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id, key: "late");
        _app.Time.SetUtcNow(new DateTimeOffset(MondayTen.AddMinutes(-30), TimeSpan.Zero));

        var retry = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), "late", default);

        retry.ShouldSucceed().Replayed.ShouldBeTrue();
    }

    [Fact]
    public async Task Reusing_a_key_with_a_different_payload_is_rejected()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id, key: "key-2");

        var different = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen.AddHours(1), f.A.Id), "key-2", default);
        var otherPhone = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen, f.A.Id, phone: "01099999999"), "key-2", default);

        different.ShouldFailWith("idempotency_key_reuse");
        otherPhone.ShouldFailWith("idempotency_key_reuse");
    }

    [Fact]
    public async Task A_parallel_twin_that_loses_the_race_replays_instead_of_conflicting()
    {
        var f = await _app.SeedAsync();
        _app.Store.BeforeSave = () =>
        {
            _app.Store.BeforeSave = null;
            // The twin request with the same key commits first.
            _app.Store.Appointments.Add(Appointment.Create(
                f.Business.Id, f.A.Id, f.Haircut, MondayTen, new CustomerInfo("Guest Customer", "+201012345678", "guest@example.com"),
                "en", null, AppointmentSource.Online, "twin", _app.NowUtc));
        };

        var result = await _app.Booking.CreatePublicAsync(BusinessSlug, Request(f, MondayTen, f.A.Id), "twin", default);

        var outcome = result.ShouldSucceed();
        outcome.Replayed.ShouldBeTrue();
        _app.Store.Appointments.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_over_long_idempotency_key_is_a_validation_error()
    {
        var f = await _app.SeedAsync();

        var result = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen, f.A.Id), new string('k', 65), default);

        result.ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Manual_booking_still_respects_working_hours_and_conflicts()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, MondayTen, f.A.Id, phone: "01011111111");

        var conflict = await _app.Booking.CreateManualAsync(Request(f, MondayTen, f.A.Id, phone: "01022222222"), null, default);
        var closed = await _app.Booking.CreateManualAsync(Request(f, Local("2026-11-02", "21:00"), f.A.Id), null, default);

        conflict.ShouldFailWith("slot_taken");
        closed.ShouldFailWith("slot_taken");
    }

    [Fact]
    public async Task Manual_booking_requires_a_business()
    {
        var f = await _app.SeedAsync();
        _app.User.UserId = Guid.NewGuid();

        var result = await _app.Booking.CreateManualAsync(Request(f, MondayTen, f.A.Id), null, default);

        result.ShouldFailWith("forbidden");
    }
}
