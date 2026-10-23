namespace Mawid.Domain.Entities;

public sealed class WorkingHour
{
    private WorkingHour()
    {
    }

    public Guid Id { get; private set; }
    public Guid StaffId { get; private set; }

    /// <summary>0 = Sunday … 6 = Saturday, same as <see cref="System.DayOfWeek"/>.</summary>
    public DayOfWeek DayOfWeek { get; private set; }

    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }

    public static WorkingHour Create(Guid staffId, DayOfWeek dayOfWeek, TimeOnly start, TimeOnly end) => new()
    {
        Id = Guid.CreateVersion7(),
        StaffId = staffId,
        DayOfWeek = dayOfWeek,
        StartTime = start,
        EndTime = end,
    };
}
