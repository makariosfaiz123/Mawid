namespace Mawid.Domain.Entities;

/// <summary>
/// One 15-minute cell of a staff member's timeline. The primary key (StaffId, SlotStartUtc) is the
/// database-level guard against double booking.
/// </summary>
public sealed class AppointmentSlot
{
    private AppointmentSlot()
    {
    }

    public AppointmentSlot(Guid staffId, DateTime slotStartUtc, Guid appointmentId)
    {
        StaffId = staffId;
        SlotStartUtc = slotStartUtc;
        AppointmentId = appointmentId;
    }

    public Guid StaffId { get; private set; }
    public DateTime SlotStartUtc { get; private set; }
    public Guid AppointmentId { get; private set; }
}
