namespace Mawid.Domain.Entities;

public sealed class StaffService
{
    private StaffService()
    {
    }

    public StaffService(Guid staffId, Guid serviceId)
    {
        StaffId = staffId;
        ServiceId = serviceId;
    }

    public Guid StaffId { get; private set; }
    public Guid ServiceId { get; private set; }
}
