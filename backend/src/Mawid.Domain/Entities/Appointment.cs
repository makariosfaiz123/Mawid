using Mawid.Domain.ValueObjects;

namespace Mawid.Domain.Entities;

public sealed class Appointment
{
    private Appointment()
    {
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid StaffId { get; private set; }
    public Guid ServiceId { get; private set; }
    public DateTime StartUtc { get; private set; }
    public DateTime EndUtc { get; private set; }
    public AppointmentStatus Status { get; private set; }
    public string ServiceName { get; private set; } = null!;
    public int DurationMinutes { get; private set; }
    public decimal Price { get; private set; }
    public string CustomerName { get; private set; } = null!;
    public string CustomerPhone { get; private set; } = null!;
    public string? CustomerEmail { get; private set; }
    public string CustomerLanguage { get; private set; } = "ar";
    public string? Notes { get; private set; }
    public AppointmentSource Source { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTime? ReminderQueuedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public Staff? Staff { get; private set; }
    public List<AppointmentSlot> Slots { get; private set; } = [];

    public bool IsCancelled => Status is AppointmentStatus.CancelledByCustomer or AppointmentStatus.CancelledByOwner;

    public static Appointment Create(
        Guid businessId,
        Guid staffId,
        Service service,
        DateTime startUtc,
        CustomerInfo customer,
        string language,
        string? notes,
        AppointmentSource source,
        string? idempotencyKey,
        DateTime nowUtc)
    {
        var id = Guid.CreateVersion7();
        var appointment = new Appointment
        {
            Id = id,
            BusinessId = businessId,
            StaffId = staffId,
            ServiceId = service.Id,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(service.DurationMinutes),
            Status = AppointmentStatus.Confirmed,
            ServiceName = service.Name,
            DurationMinutes = service.DurationMinutes,
            Price = service.Price,
            CustomerName = customer.Name,
            CustomerPhone = customer.Phone,
            CustomerEmail = customer.Email,
            CustomerLanguage = language,
            Notes = notes,
            Source = source,
            IdempotencyKey = idempotencyKey,
            CreatedAtUtc = nowUtc,
        };

        for (var k = 0; k < service.DurationMinutes / Service.SlotMinutes; k++)
        {
            appointment.Slots.Add(new AppointmentSlot(staffId, startUtc.AddMinutes(k * Service.SlotMinutes), id));
        }

        return appointment;
    }

    public DateTime CancelUntilUtc(int cancellationCutoffMinutes) => StartUtc.AddMinutes(-cancellationCutoffMinutes);

    public bool CanBeCancelledByCustomer(DateTime nowUtc, int cancellationCutoffMinutes) =>
        Status == AppointmentStatus.Confirmed && nowUtc <= CancelUntilUtc(cancellationCutoffMinutes);

    public void CancelByCustomer(DateTime nowUtc) => Cancel(AppointmentStatus.CancelledByCustomer, nowUtc, null);

    public void CancelByOwner(DateTime nowUtc, string? reason) =>
        Cancel(AppointmentStatus.CancelledByOwner, nowUtc, reason);

    public void Complete(DateTime nowUtc) => Finish(AppointmentStatus.Completed, nowUtc);

    public void MarkNoShow(DateTime nowUtc) => Finish(AppointmentStatus.NoShow, nowUtc);

    public void QueueReminder(DateTime nowUtc) => ReminderQueuedAtUtc = nowUtc;

    private void Cancel(AppointmentStatus target, DateTime nowUtc, string? reason)
    {
        if (Status != AppointmentStatus.Confirmed)
        {
            throw new InvalidOperationException($"Cannot cancel an appointment in status {Status}.");
        }

        Status = target;
        CancelledAtUtc = nowUtc;
        CancellationReason = reason;
        Slots.Clear();
    }

    private void Finish(AppointmentStatus target, DateTime nowUtc)
    {
        if (Status != AppointmentStatus.Confirmed)
        {
            throw new InvalidOperationException($"Cannot change an appointment in status {Status} to {target}.");
        }

        if (nowUtc < StartUtc)
        {
            throw new InvalidOperationException("An appointment cannot be completed before it starts.");
        }

        Status = target;
    }
}
