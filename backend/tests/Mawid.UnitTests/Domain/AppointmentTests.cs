using Mawid.Application.Common;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.ValueObjects;

namespace Mawid.UnitTests.Domain;

public sealed class AppointmentTests
{
    private static readonly DateTime Start = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

    private static Appointment Create(int durationMinutes = 45)
    {
        var service = Service.Create(Guid.NewGuid(), "Cut + beard", null, durationMinutes, 200m, 0, Start);
        return Appointment.Create(
            service.BusinessId, Guid.NewGuid(), service, Start,
            new CustomerInfo("Guest", "+201012345678", null), "ar", null, AppointmentSource.Manual, null, Start.AddDays(-1));
    }

    [Theory]
    [InlineData(15, 1)]
    [InlineData(45, 3)]
    [InlineData(90, 6)]
    [InlineData(480, 32)]
    public void A_booking_occupies_duration_over_15_cells_on_the_staff_timeline(int duration, int cells)
    {
        var appointment = Create(duration);

        appointment.Slots.Count.ShouldBe(cells);
        appointment.Slots.Select(s => s.SlotStartUtc).ShouldBe(
            Enumerable.Range(0, cells).Select(k => Start.AddMinutes(15 * k)).ToList());
        appointment.Slots.ShouldAllBe(s => s.StaffId == appointment.StaffId && s.AppointmentId == appointment.Id);
        appointment.EndUtc.ShouldBe(Start.AddMinutes(duration));
    }

    [Fact]
    public void Cancelling_frees_the_slots_and_records_who_and_when()
    {
        var appointment = Create();

        appointment.CancelByOwner(Start.AddHours(-3), "ill");

        appointment.Status.ShouldBe(AppointmentStatus.CancelledByOwner);
        appointment.Slots.ShouldBeEmpty();
        appointment.CancelledAtUtc.ShouldBe(Start.AddHours(-3));
        appointment.CancellationReason.ShouldBe("ill");
        appointment.IsCancelled.ShouldBeTrue();
    }

    [Fact]
    public void Only_confirmed_appointments_can_change_state()
    {
        var cancelled = Create();
        cancelled.CancelByCustomer(Start.AddHours(-5));
        var completed = Create();
        completed.Complete(Start.AddHours(1));

        Should.Throw<InvalidOperationException>(() => cancelled.CancelByOwner(Start, null));
        Should.Throw<InvalidOperationException>(() => cancelled.Complete(Start.AddHours(1)));
        Should.Throw<InvalidOperationException>(() => completed.MarkNoShow(Start.AddHours(1)));
        Should.Throw<InvalidOperationException>(() => completed.CancelByCustomer(Start));
    }

    [Fact]
    public void Completing_before_the_start_is_rejected()
    {
        Should.Throw<InvalidOperationException>(() => Create().Complete(Start.AddMinutes(-1)));
        Should.Throw<InvalidOperationException>(() => Create().MarkNoShow(Start.AddMinutes(-1)));
    }

    [Fact]
    public void The_customer_cutoff_is_inclusive()
    {
        var appointment = Create();

        appointment.CanBeCancelledByCustomer(Start.AddMinutes(-240), 240).ShouldBeTrue();
        appointment.CanBeCancelledByCustomer(Start.AddMinutes(-239), 240).ShouldBeFalse();
        appointment.CancelUntilUtc(240).ShouldBe(Start.AddMinutes(-240));
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(480, true)]
    [InlineData(0, false)]
    [InlineData(10, false)]
    [InlineData(30 * 17, false)] // 510 > 480
    [InlineData(20, false)]
    public void Service_durations_are_multiples_of_15_between_15_and_480(int minutes, bool valid)
    {
        Service.IsValidDuration(minutes).ShouldBe(valid);
    }

    [Fact]
    public void Staff_service_assignment_replaces_the_set()
    {
        var staff = Staff.Create(Guid.NewGuid(), "Ahmed", null, 0, Start);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        staff.SetServices([a, b]);
        staff.SetServices([b, c]);

        staff.ServiceIds.ShouldBe([b, c], ignoreOrder: true);
        staff.Offers(a).ShouldBeFalse();
        staff.Offers(c).ShouldBeTrue();
    }

    [Fact]
    public void Refresh_tokens_know_when_they_are_active()
    {
        var token = RefreshToken.Create(Guid.NewGuid(), "hash", Start, Start.AddDays(7));

        token.IsActive(Start.AddDays(6)).ShouldBeTrue();
        token.IsActive(Start.AddDays(7)).ShouldBeFalse();

        token.Revoke(Start.AddDays(1), Guid.NewGuid());
        token.IsActive(Start.AddDays(2)).ShouldBeFalse();
        token.IsRevoked.ShouldBeTrue();
    }

    [Fact]
    public void Outbox_failures_are_counted_and_truncated()
    {
        var message = EmailOutboxMessage.Create(null, EmailKind.Reminder, "a@b.com", "A", "s", "<p/>", Start);

        message.RecordFailure(new string('x', 900));

        message.Attempts.ShouldBe(1);
        message.LastError!.Length.ShouldBe(500);
        message.MarkSent(Start);
        message.SentAtUtc.ShouldBe(Start);
        message.LastError.ShouldBeNull();
    }

    [Theory]
    [InlineData("+201012345678", "+20101****678")]
    [InlineData("", "")]
    [InlineData("123", "***")]
    public void Phones_are_masked_for_logs(string phone, string expected) => LogMask.Phone(phone).ShouldBe(expected);

    [Theory]
    [InlineData("ahmed@gmail.com", "a***@gmail.com")]
    [InlineData("", "")]
    [InlineData("nonsense", "***")]
    public void Emails_are_masked_for_logs(string email, string expected) => LogMask.Email(email).ShouldBe(expected);
}
