namespace Mawid.Domain.Entities;

public sealed class Business
{
    public const int DefaultMinNoticeMinutes = 120;
    public const int DefaultMaxAdvanceDays = 60;
    public const int DefaultCancellationCutoffMinutes = 240;
    public const string DefaultTimeZoneId = "Africa/Cairo";

    private Business()
    {
    }

    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public string? Description { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }
    public string TimeZoneId { get; private set; } = null!;
    public int MinNoticeMinutes { get; private set; }
    public int MaxAdvanceDays { get; private set; }
    public int CancellationCutoffMinutes { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static Business Create(
        Guid ownerUserId,
        string name,
        string slug,
        string? description,
        string? phone,
        string? address,
        string timeZoneId,
        DateTime nowUtc) => new()
        {
            Id = Guid.CreateVersion7(),
            OwnerUserId = ownerUserId,
            Name = name,
            Slug = slug,
            Description = description,
            Phone = phone,
            Address = address,
            TimeZoneId = timeZoneId,
            MinNoticeMinutes = DefaultMinNoticeMinutes,
            MaxAdvanceDays = DefaultMaxAdvanceDays,
            CancellationCutoffMinutes = DefaultCancellationCutoffMinutes,
            IsActive = true,
            CreatedAtUtc = nowUtc,
        };

    /// <summary>Slug and time zone are immutable and therefore not part of this update.</summary>
    public void Update(
        string name,
        string? description,
        string? phone,
        string? address,
        int minNoticeMinutes,
        int maxAdvanceDays,
        int cancellationCutoffMinutes,
        bool isActive)
    {
        Name = name;
        Description = description;
        Phone = phone;
        Address = address;
        MinNoticeMinutes = minNoticeMinutes;
        MaxAdvanceDays = maxAdvanceDays;
        CancellationCutoffMinutes = cancellationCutoffMinutes;
        IsActive = isActive;
    }
}
