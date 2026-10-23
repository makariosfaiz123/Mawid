namespace Mawid.Domain.Entities;

public sealed class Service
{
    public const int SlotMinutes = 15;
    public const int MinDurationMinutes = 15;
    public const int MaxDurationMinutes = 480;

    private Service()
    {
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public int DurationMinutes { get; private set; }
    public decimal Price { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static bool IsValidDuration(int minutes) =>
        minutes is >= MinDurationMinutes and <= MaxDurationMinutes && minutes % SlotMinutes == 0;

    public static Service Create(
        Guid businessId,
        string name,
        string? description,
        int durationMinutes,
        decimal price,
        int sortOrder,
        DateTime nowUtc) => new()
        {
            Id = Guid.CreateVersion7(),
            BusinessId = businessId,
            Name = name,
            Description = description,
            DurationMinutes = durationMinutes,
            Price = price,
            IsActive = true,
            SortOrder = sortOrder,
            CreatedAtUtc = nowUtc,
        };

    public void Update(string name, string? description, int durationMinutes, decimal price, int? sortOrder, bool isActive)
    {
        Name = name;
        Description = description;
        DurationMinutes = durationMinutes;
        Price = price;
        IsActive = isActive;
        if (sortOrder.HasValue)
        {
            SortOrder = sortOrder.Value;
        }
    }

    public void Archive() => IsActive = false;
}
