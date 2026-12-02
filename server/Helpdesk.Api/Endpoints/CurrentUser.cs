using System.Security.Claims;
using Helpdesk.Api.Domain;

namespace Helpdesk.Api.Endpoints;

public static class CurrentUser
{
    public static int UserId(this ClaimsPrincipal me) =>
        int.Parse(me.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Not signed in."));

    /// <summary>Support staff = agents and admins.</summary>
    public static bool IsStaff(this ClaimsPrincipal me) =>
        me.IsInRole(nameof(Role.Agent)) || me.IsInRole(nameof(Role.Admin));
}
