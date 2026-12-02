namespace Helpdesk.Api.Domain;

/// <summary>
/// Service level agreement: how fast a ticket must be resolved, by priority.
/// </summary>
public static class Sla
{
    public static TimeSpan ResolveWithin(Priority priority) => priority switch
    {
        Priority.Urgent => TimeSpan.FromHours(4),
        Priority.High => TimeSpan.FromHours(8),
        Priority.Medium => TimeSpan.FromHours(24),
        _ => TimeSpan.FromHours(72),
    };

    public static DateTime DueAt(DateTime createdAt, Priority priority) => createdAt + ResolveWithin(priority);

    public static bool IsDone(TicketStatus status) => status is TicketStatus.Resolved or TicketStatus.Closed;

    public static bool IsOverdue(TicketStatus status, DateTime dueAt, DateTime now) => !IsDone(status) && now > dueAt;
}
