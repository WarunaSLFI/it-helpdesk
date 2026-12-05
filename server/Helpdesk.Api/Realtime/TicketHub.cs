using Helpdesk.Api.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Helpdesk.Api.Realtime;

/// <summary>
/// Live updates for the ticket queue and ticket pages.
/// The hub only sends "ticket #id changed". The browser then loads the ticket through the normal API,
/// so the same access rules apply and no ticket data is pushed to someone who may not see it.
/// </summary>
[Authorize]
public class TicketHub : Hub
{
    public const string Path = "/api/hubs/tickets";
    public const string StaffGroup = "staff";
    public static string UserGroup(int userId) => $"user-{userId}";

    public override async Task OnConnectedAsync()
    {
        var me = Context.User!;
        // Staff see every ticket, users only their own.
        var group = me.IsStaff() ? StaffGroup : UserGroup(me.UserId());
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        await base.OnConnectedAsync();
    }
}

/// <summary>Tells the right browsers that a ticket changed.</summary>
public class TicketNotifier(IHubContext<TicketHub> hub)
{
    public const string Event = "ticketChanged";

    /// <param name="ownerId">The user who opened the ticket.</param>
    /// <param name="staffOnly">True for changes the owner can't see, like an internal note.</param>
    public Task TicketChanged(int ticketId, int ownerId, bool staffOnly = false)
    {
        var groups = staffOnly
            ? new[] { TicketHub.StaffGroup }
            : new[] { TicketHub.StaffGroup, TicketHub.UserGroup(ownerId) };
        return hub.Clients.Groups(groups).SendAsync(Event, new { id = ticketId });
    }
}
