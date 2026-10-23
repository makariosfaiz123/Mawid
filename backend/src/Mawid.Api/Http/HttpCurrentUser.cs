using Mawid.Application.Abstractions;

namespace Mawid.Api.Http;

/// <summary>Reads the signed-in user from the validated JWT (<c>sub</c> claim; inbound claim mapping is off).</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;
}
