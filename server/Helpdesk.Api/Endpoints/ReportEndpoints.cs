using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public record DayCountDto(DateOnly Date, int Created, int Resolved);
public record SlaRowDto(Priority Priority, int Resolved, int OnTime);
public record CategoryCountDto(Category Category, int Active);
public record AgentLoadDto(PersonDto Agent, int Active, int Overdue);

public record ReportDto(
    int Days,
    List<DayCountDto> Daily,
    double? SlaMetPercent,
    int ResolvedInPeriod,
    double? AvgResolutionHours,
    List<SlaRowDto> SlaByPriority,
    List<CategoryCountDto> ActiveByCategory,
    List<AgentLoadDto> AgentLoad);

/// <summary>Reports for support staff: trends, SLA results and workload.</summary>
public static class ReportEndpoints
{
    public static readonly int[] AllowedDays = [7, 14, 30];

    public static void MapReports(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/reports", async (HelpdeskDb db, int? days) =>
        {
            var period = days ?? 14;
            if (!AllowedDays.Contains(period))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["days"] = ["Choose 7, 14 or 30 days."] });

            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            var firstDay = today.AddDays(-(period - 1));
            var from = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

            // Tickets that were created in the period, resolved in it, or are still open.
            var rows = await db.Tickets.AsNoTracking()
                .Where(t => t.CreatedAt >= from || t.ResolvedAt >= from
                    || (t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed))
                .Select(t => new { t.Status, t.Priority, t.Category, t.AssigneeId, t.CreatedAt, t.ResolvedAt, t.DueAt })
                .ToListAsync();

            var daily = Enumerable.Range(0, period)
                .Select(i => firstDay.AddDays(i))
                .Select(d => new DayCountDto(
                    d,
                    rows.Count(t => DateOnly.FromDateTime(t.CreatedAt) == d),
                    rows.Count(t => t.ResolvedAt is { } r && DateOnly.FromDateTime(r) == d)))
                .ToList();

            var resolved = rows.Where(t => t.ResolvedAt >= from).ToList();
            var active = rows.Where(t => !Sla.IsDone(t.Status)).ToList();

            var agents = await db.Users.AsNoTracking()
                .Where(u => u.Role != Role.User)
                .OrderBy(u => u.Name)
                .Select(u => new PersonDto(u.Id, u.Name))
                .ToListAsync();

            return Results.Ok(new ReportDto(
                Days: period,
                Daily: daily,
                SlaMetPercent: resolved.Count == 0 ? null
                    : Math.Round(100.0 * resolved.Count(t => t.ResolvedAt <= t.DueAt) / resolved.Count, 1),
                ResolvedInPeriod: resolved.Count,
                AvgResolutionHours: resolved.Count == 0 ? null
                    : Math.Round(resolved.Average(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalHours), 1),
                SlaByPriority: Enum.GetValues<Priority>().Reverse()
                    .Select(p => new SlaRowDto(
                        p,
                        resolved.Count(t => t.Priority == p),
                        resolved.Count(t => t.Priority == p && t.ResolvedAt <= t.DueAt)))
                    .ToList(),
                ActiveByCategory: Enum.GetValues<Category>()
                    .Select(c => new CategoryCountDto(c, active.Count(t => t.Category == c)))
                    .OrderByDescending(c => c.Active)
                    .ToList(),
                AgentLoad: agents
                    .Select(a => new AgentLoadDto(
                        a,
                        active.Count(t => t.AssigneeId == a.Id),
                        active.Count(t => t.AssigneeId == a.Id && t.DueAt < now)))
                    .Append(new AgentLoadDto(
                        new PersonDto(0, "Unassigned"),
                        active.Count(t => t.AssigneeId is null),
                        active.Count(t => t.AssigneeId is null && t.DueAt < now)))
                    .ToList()));
        })
        .RequireAuthorization("Staff")
        .WithTags("Reports")
        .WithSummary("Trends, SLA results and workload")
        .WithDescription("`days` is 7, 14 or 30 (default 14).")
        .Produces<ReportDto>()
        .ProducesValidationProblem();
    }
}
