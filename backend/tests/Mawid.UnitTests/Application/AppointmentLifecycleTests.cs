using Mawid.Application.Abstractions;
using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.UnitTests.Support;
using NSubstitute;
using static Mawid.UnitTests.Support.TestApp;

namespace Mawid.UnitTests.Application;

public sealed class AppointmentLifecycleTests
{
    private readonly TestApp _app = new();

    private static readonly DateTime MondayTen = Local("2026-11-02", "10:00");

    private void SetNow(DateTime utc) => _app.Time.SetUtcNow(new DateTimeOffset(utc, TimeSpan.Zero));

    private async Task<(TestApp.Fixture F, BookingResponse Booking)> BookedAsync()
    {
        var f = await _app.SeedAsync();
        var outcome = await _app.BookOnlineAsync(f, MondayTen, f.A.Id);
        return (f, outcome.Appointment);
    }

    // ----- guest cancellation -----

    [Fact]
    public async Task A_customer_can_cancel_before_the_cutoff_and_the_slots_are_freed()
    {
        var (f, booking) = await BookedAsync();

        var result = await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default);

        var dto = result.ShouldSucceed();
        dto.Status.ShouldBe(AppointmentStatus.CancelledByCustomer);
        dto.CanCancel.ShouldBeFalse();
        _app.Store.Appointments.Single().Slots.ShouldBeEmpty();
        _app.Store.Outbox.Select(m => m.Kind).ShouldBe([EmailKind.BookingConfirmation, EmailKind.CancellationByCustomer]);
        await _app.Notifier.Received(1).AppointmentCancelledAsync(
            f.Business.Id, Arg.Is<AppointmentEventPayload>(p => p.Id == booking.Id), Arg.Any<CancellationToken>());

        // The freed time can be booked again.
        var rebook = await _app.Booking.CreatePublicAsync(
            BusinessSlug, Request(f, MondayTen, f.A.Id, phone: "01099999999"), null, default);
        rebook.ShouldSucceed();
    }

    [Fact]
    public async Task Cancelling_exactly_at_the_cutoff_is_allowed()
    {
        var (_, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(-240));

        (await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default)).ShouldSucceed();
    }

    [Fact]
    public async Task Cancelling_one_second_after_the_cutoff_is_rejected()
    {
        var (_, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(-240).AddSeconds(1));

        (await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default)).ShouldFailWith("cancellation_window_closed");
        _app.Store.Appointments.Single().Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task Cancelling_twice_as_the_customer_is_idempotent()
    {
        var (_, booking) = await BookedAsync();

        await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default);
        var second = await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default);

        second.ShouldSucceed().Status.ShouldBe(AppointmentStatus.CancelledByCustomer);
        _app.Store.Outbox.Count(m => m.Kind == EmailKind.CancellationByCustomer).ShouldBe(1);
    }

    [Fact]
    public async Task A_wrong_manage_token_is_rejected_before_any_lookup()
    {
        var (_, booking) = await BookedAsync();

        (await _app.Booking.CancelPublicAsync(booking.Id, "wrong", default)).ShouldFailWith("invalid_token");
        (await _app.Booking.CancelPublicAsync(booking.Id, null, default)).ShouldFailWith("invalid_token");
        (await _app.Booking.GetPublicAsync(booking.Id, "wrong", default)).ShouldFailWith("invalid_token");
        (await _app.Booking.CancelPublicAsync(Guid.NewGuid(), booking.ManageToken, default)).ShouldFailWith("invalid_token");
    }

    [Fact]
    public async Task A_valid_token_for_a_missing_appointment_is_not_found()
    {
        await _app.SeedAsync();
        var id = Guid.NewGuid();

        (await _app.Booking.GetPublicAsync(id, _app.Tokens.Create(id), default)).ShouldFailWith("not_found");
    }

    [Fact]
    public async Task The_public_view_reports_cancellability_and_business_contact()
    {
        var (_, booking) = await BookedAsync();

        var dto = (await _app.Booking.GetPublicAsync(booking.Id, booking.ManageToken, default)).ShouldSucceed();

        dto.CanCancel.ShouldBeTrue();
        dto.CancelUntilUtc.ShouldBe(MondayTen.AddMinutes(-240));
        dto.LocalDate.ShouldBe(new DateOnly(2026, 11, 2));
        dto.LocalStartTime.ShouldBe("10:00");
        dto.Staff.Name.ShouldBe("Ahmed");
        dto.Business.Slug.ShouldBe(BusinessSlug);

        SetNow(MondayTen.AddMinutes(-60));
        (await _app.Booking.GetPublicAsync(booking.Id, booking.ManageToken, default)).ShouldSucceed().CanCancel.ShouldBeFalse();
    }

    [Fact]
    public async Task A_customer_cannot_cancel_an_appointment_the_owner_already_cancelled()
    {
        var (_, booking) = await BookedAsync();
        (await _app.OwnerAppointments.CancelAsync(booking.Id, null, default)).ShouldSucceed();

        (await _app.Booking.CancelPublicAsync(booking.Id, booking.ManageToken, default)).ShouldFailWith("invalid_status_transition");
    }

    // ----- owner transitions -----

    [Fact]
    public async Task The_owner_can_cancel_before_start_with_a_reason_that_reaches_the_email()
    {
        var (_, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(-30)); // inside the customer cutoff: the owner is not bound by it

        var result = await _app.OwnerAppointments.CancelAsync(booking.Id, new CancelAppointmentRequest("Stylist is ill", null), default);

        var dto = result.ShouldSucceed();
        dto.Status.ShouldBe(AppointmentStatus.CancelledByOwner);
        dto.CancellationReason.ShouldBe("Stylist is ill");
        _app.Store.Appointments.Single().Slots.ShouldBeEmpty();
        _app.Renderer.Rendered.Last().Kind.ShouldBe(EmailKind.CancellationByOwner);
        _app.Renderer.Rendered.Last().Reason.ShouldBe("Stylist is ill");
    }

    [Fact]
    public async Task Owner_cancel_is_idempotent()
    {
        var (_, booking) = await BookedAsync();
        await _app.OwnerAppointments.CancelAsync(booking.Id, null, default);

        (await _app.OwnerAppointments.CancelAsync(booking.Id, null, default)).ShouldSucceed();

        _app.Store.Outbox.Count(m => m.Kind == EmailKind.CancellationByOwner).ShouldBe(1);
    }

    [Fact]
    public async Task The_owner_cannot_cancel_after_the_appointment_started()
    {
        var (_, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(1));

        (await _app.OwnerAppointments.CancelAsync(booking.Id, null, default)).ShouldFailWith("invalid_status_transition");
    }

    [Fact]
    public async Task Complete_and_no_show_require_the_appointment_to_have_started()
    {
        var (_, booking) = await BookedAsync();

        (await _app.OwnerAppointments.CompleteAsync(booking.Id, null, default)).ShouldFailWith("invalid_status_transition");
        (await _app.OwnerAppointments.MarkNoShowAsync(booking.Id, null, default)).ShouldFailWith("invalid_status_transition");

        SetNow(MondayTen);
        var done = (await _app.OwnerAppointments.CompleteAsync(booking.Id, null, default)).ShouldSucceed();
        done.Status.ShouldBe(AppointmentStatus.Completed);
    }

    [Fact]
    public async Task Terminal_states_cannot_be_changed_but_repeating_the_same_action_is_idempotent()
    {
        var (_, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(30));
        await _app.OwnerAppointments.CompleteAsync(booking.Id, null, default);

        (await _app.OwnerAppointments.CompleteAsync(booking.Id, null, default)).ShouldSucceed();
        (await _app.OwnerAppointments.MarkNoShowAsync(booking.Id, null, default)).ShouldFailWith("invalid_status_transition");
        (await _app.OwnerAppointments.CancelAsync(booking.Id, null, default)).ShouldFailWith("invalid_status_transition");
    }

    [Fact]
    public async Task Marking_no_show_keeps_the_slots_and_notifies_the_owner_hub()
    {
        var (f, booking) = await BookedAsync();
        SetNow(MondayTen.AddMinutes(45));

        var dto = (await _app.OwnerAppointments.MarkNoShowAsync(booking.Id, null, default)).ShouldSucceed();

        dto.Status.ShouldBe(AppointmentStatus.NoShow);
        _app.Store.Appointments.Single().Slots.Count.ShouldBe(2);
        await _app.Notifier.Received(1).AppointmentUpdatedAsync(
            f.Business.Id, Arg.Is<AppointmentEventPayload>(p => p.Status == "NoShow"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_row_version_conflict_maps_to_concurrency_conflict()
    {
        var (_, booking) = await BookedAsync();
        _app.Store.BeforeSave = () =>
        {
            _app.Store.Appointments.Clear(); // the row is no longer what this request loaded
            throw new ConcurrencyConflictException(new InvalidOperationException("stale"));
        };

        var result = await _app.OwnerAppointments.CancelAsync(booking.Id, new CancelAppointmentRequest(null, "AAAAAAAAB9E="), default);

        result.ShouldFailWith("concurrency_conflict");
    }

    [Fact]
    public async Task A_malformed_row_version_is_a_validation_error()
    {
        var (_, booking) = await BookedAsync();

        var result = await _app.OwnerAppointments.CancelAsync(booking.Id, new CancelAppointmentRequest(null, "not base64!"), default);

        result.ShouldFailWith("validation_failed");
    }

    // ----- tenancy -----

    [Fact]
    public async Task An_owner_cannot_see_or_change_another_business_appointment()
    {
        var (_, booking) = await BookedAsync();
        var otherOwner = Guid.NewGuid();
        _app.Store.Add(Business.Create(otherOwner, "Other", "other-biz", null, null, null, "Africa/Cairo", _app.NowUtc));
        await _app.Store.SaveChangesAsync(default);
        var otherAccessor = new Mawid.Application.Services.CurrentBusinessAccessor(
            new FakeCurrentUser { UserId = otherOwner }, _app.Store);
        var otherService = new Mawid.Application.Services.OwnerAppointmentService(
            _app.Store, _app.Store, _app.Store, _app.Tokens, otherAccessor, _app.Notifications, _app.Time);

        (await otherService.GetAsync(booking.Id, default)).ShouldFailWith("not_found");
        (await otherService.CancelAsync(booking.Id, null, default)).ShouldFailWith("not_found");
        (await otherService.CompleteAsync(booking.Id, null, default)).ShouldFailWith("not_found");
        _app.Store.Appointments.Single().Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    // ----- listing -----

    [Fact]
    public async Task Listing_validates_ranges_and_filters_by_status_and_staff()
    {
        var f = await _app.SeedAsync();
        var a = await _app.BookOnlineAsync(f, MondayTen, f.A.Id, phone: "01011111111");
        await _app.BookOnlineAsync(f, Local("2026-11-02", "11:00"), f.B.Id, phone: "01022222222");
        await _app.Booking.CancelPublicAsync(a.Appointment.Id, a.Appointment.ManageToken, default);
        var from = new DateOnly(2026, 11, 2);

        var all = (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from, null, null, null, null), default)).ShouldSucceed();
        var byStaff = (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from, f.B.Id, null, null, null), default)).ShouldSucceed();
        var cancelled = (await _app.OwnerAppointments.ListAsync(
            new OwnerAppointmentListQuery(from, from, null, AppointmentStatus.CancelledByCustomer, null, null), default)).ShouldSucceed();

        all.TotalCount.ShouldBe(2);
        all.Items.Select(i => i.LocalStartTime).ShouldBe(["10:00", "11:00"]);
        byStaff.Items.ShouldHaveSingleItem().Staff.Name.ShouldBe("Mahmoud");
        cancelled.Items.ShouldHaveSingleItem().Status.ShouldBe(AppointmentStatus.CancelledByCustomer);

        (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(null, from, null, null, null, null), default)).ShouldFailWith("validation_failed");
        (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from.AddDays(92), null, null, null, null), default)).ShouldFailWith("validation_failed");
        (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from.AddDays(91), null, null, null, null), default)).ShouldSucceed();
        (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from, null, null, 1, 101), default)).ShouldFailWith("validation_failed");
        (await _app.OwnerAppointments.ListAsync(new OwnerAppointmentListQuery(from, from, null, null, 0, 10), default)).ShouldFailWith("validation_failed");
    }
}
