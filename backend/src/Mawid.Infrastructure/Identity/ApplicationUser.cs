using Microsoft.AspNetCore.Identity;

namespace Mawid.Infrastructure.Identity;

/// <summary>Identity user. Lives in Infrastructure; the Domain only knows an <c>OwnerUserId</c>.</summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
}
