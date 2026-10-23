namespace Mawid.Domain.Entities;

public sealed class TimeOff
{
    private TimeOff()
    {
    }

    public Guid Id { get; private set; }
    public Guid StaffId { get; private set; }

    /// <summary>Business-local whole days, both ends inclusive.</summary>
    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }
    public string? Reason { get; private set; }

    public static TimeOff Create(Guid staffId, DateOnly startDate, DateOnly endDate, string? reason) => new()
    {
        Id = Guid.CreateVersion7(),
        StaffId = staffId,
        StartDate = startDate,
        EndDate = endDate,
        Reason = reason,
    };

    public bool Covers(DateOnly date) => date >= StartDate && date <= EndDate;
}
