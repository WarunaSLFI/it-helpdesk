using System.Security.Claims;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public record StatsDto(
    int Active, int Overdue, int Unassigned, int AssignedToMe,
    int ResolvedLast7Days, double? AvgResolutionHours,
    Dictionary<string, int> ByStatus, Dictionary<string, int> ActiveByPriority);

public static class StatsEndpoints
{
    public static void MapStats(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/stats", async (HelpdeskDb db, ClaimsPrincipal me) =>
        {
            var now = DateTime.UtcNow;
            var userId = me.UserId();
            var query = db.Tickets.AsNoTracking();
            if (!me.IsStaff()) query = query.Where(t => t.CreatedById == userId);

            // Small numbers of columns only; the counting is cheap to do here.
            var rows = await query
                .Select(t => new { t.Status, t.Priority, t.AssigneeId, t.DueAt, t.CreatedAt, t.ResolvedAt })
                .ToListAsync();

            var active = rows.Where(t => !Sla.IsDone(t.Status)).ToList();
            var resolved30 = rows
                .Where(t => t.ResolvedAt is { } r && r >= now.AddDays(-30))
                .Select(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalHours)
                .ToList();

            return Results.Ok(new StatsDto(
                Active: active.Count,
                Overdue: active.Count(t => t.DueAt < now),
                Unassigned: active.Count(t => t.AssigneeId is null),
                AssignedToMe: active.Count(t => t.AssigneeId == userId),
                ResolvedLast7Days: rows.Count(t => t.ResolvedAt >= now.AddDays(-7)),
                AvgResolutionHours: resolved30.Count == 0 ? null : Math.Round(resolved30.Average(), 1),
                ByStatus: Enum.GetValues<TicketStatus>().ToDictionary(s => s.ToString(), s => rows.Count(t => t.Status == s)),
                ActiveByPriority: Enum.GetValues<Priority>().ToDictionary(p => p.ToString(), p => active.Count(t => t.Priority == p))));
        })
        .RequireAuthorization()
        .WithTags("Stats")
        .WithSummary("Numbers for the dashboard")
        .WithDescription("Users get numbers for their own tickets, staff for all tickets.")
        .Produces<StatsDto>();
    }
}
