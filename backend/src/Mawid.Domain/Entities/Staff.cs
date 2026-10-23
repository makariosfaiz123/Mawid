namespace Mawid.Domain.Entities;

public sealed class Staff
{
    private Staff()
    {
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Phone { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public List<StaffService> ServiceLinks { get; private set; } = [];

    public IEnumerable<Guid> ServiceIds => ServiceLinks.Select(l => l.ServiceId);

    public static Staff Create(Guid businessId, string name, string? phone, int sortOrder, DateTime nowUtc) => new()
    {
        Id = Guid.CreateVersion7(),
        BusinessId = businessId,
        Name = name,
        Phone = phone,
        IsActive = true,
        SortOrder = sortOrder,
        CreatedAtUtc = nowUtc,
    };

    public void Update(string name, string? phone, int? sortOrder, bool isActive)
    {
        Name = name;
        Phone = phone;
        IsActive = isActive;
        if (sortOrder.HasValue)
        {
            SortOrder = sortOrder.Value;
        }
    }

    public void Archive() => IsActive = false;

    public bool Offers(Guid serviceId) => ServiceLinks.Any(l => l.ServiceId == serviceId);

    /// <summary>Replaces the set of offered services. Requires <see cref="ServiceLinks"/> to be loaded.</summary>
    public void SetServices(IEnumerable<Guid> serviceIds)
    {
        var wanted = serviceIds.ToHashSet();
        ServiceLinks.RemoveAll(l => !wanted.Contains(l.ServiceId));
        var existing = ServiceLinks.Select(l => l.ServiceId).ToHashSet();
        foreach (var id in wanted.Where(id => !existing.Contains(id)))
        {
            ServiceLinks.Add(new StaffService(Id, id));
        }
    }
}
