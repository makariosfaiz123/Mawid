using Mawid.Application.Common;
using Mawid.Domain.Repositories;
using Mawid.Domain.ValueObjects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Mawid.Api.Realtime;

public static class HubGroups
{
    public static string Business(string slug) => $"biz:{slug}";

    public static string Owner(Guid businessId) => $"owner:{businessId}";
}

public static class HubEvents
{
    public const string SlotsChanged = "SlotsChanged";
    public const string AppointmentCreated = "AppointmentCreated";
    public const string AppointmentUpdated = "AppointmentUpdated";
    public const string AppointmentCancelled = "AppointmentCancelled";
}

/// <summary>
/// Anonymous. Receives non-sensitive "slots changed" pings for one business. The slug is validated for format
/// only (no database hit): an unknown slug simply never receives anything.
/// </summary>
public sealed class PublicHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var slug = Context.GetHttpContext()?.Request.Query["slug"].ToString();
        if (!SlugRules.IsValidFormat(slug))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Business(slug!));
        await base.OnConnectedAsync();
    }
}

/// <summary>Owner-only. Joins the group of the owner's business and receives appointment events.</summary>
[Authorize(Roles = Roles.Owner)]
public sealed class OwnerHub(IBusinessRepository businesses) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var sub = Context.User?.FindFirst("sub")?.Value;
        var business = Guid.TryParse(sub, out var ownerId)
            ? await businesses.GetByOwnerAsync(ownerId, Context.ConnectionAborted)
            : null;
        if (business is null)
        {
            // No business yet: nothing to listen to. The client reconnects after onboarding.
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, HubGroups.Owner(business.Id));
        await base.OnConnectedAsync();
    }
}
