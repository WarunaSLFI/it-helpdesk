using System.Security.Claims;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Helpdesk.Api.Messaging;
using Helpdesk.Api.Messaging.Outbox;
using Helpdesk.Api.Realtime;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public record PersonDto(int Id, string Name);

public record TicketSummaryDto(
    int Id, string Title, Category Category, Priority Priority, TicketStatus Status,
    PersonDto CreatedBy, PersonDto? Assignee,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime DueAt, bool IsOverdue, int CommentCount);

public record CommentDto(int Id, PersonDto Author, string Body, bool IsInternal, DateTime CreatedAt);
public record EventDto(int Id, PersonDto Actor, string Field, string? OldValue, string? NewValue, DateTime CreatedAt);

public record TicketDetailDto(
    int Id, string Title, string Description, Category Category, Priority Priority, TicketStatus Status,
    PersonDto CreatedBy, PersonDto? Assignee,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime DueAt, DateTime? ResolvedAt, bool IsOverdue,
    List<CommentDto> Comments, List<EventDto> Events);

public record TicketCreatedDto(int Id);

public record CreateTicketRequest(string? Title, string? Description, Category Category, Priority Priority);
public record UpdateTicketRequest(TicketStatus? Status, Priority? Priority, int? AssigneeId, bool? Unassign);
public record CreateCommentRequest(string? Body, bool IsInternal);

public static class TicketEndpoints
{
    public static void MapTickets(this IEndpointRouteBuilder app)
    {
        var tickets = app.MapGroup("/api/tickets").RequireAuthorization().WithTags("Tickets");

        tickets.MapGet("", async (
            HelpdeskDb db, ClaimsPrincipal me,
            TicketStatus? status, Priority? priority, string? assignee, string? view, string? q) =>
        {
            var now = DateTime.UtcNow;
            var query = db.Tickets.AsNoTracking();

            // Normal users only ever see their own tickets.
            if (!me.IsStaff()) query = query.Where(t => t.CreatedById == me.UserId());

            if (status is not null) query = query.Where(t => t.Status == status);
            else if (view == "active") query = query.Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);
            else if (view == "overdue") query = query.Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed && t.DueAt < now);

            if (priority is not null) query = query.Where(t => t.Priority == priority);
            if (assignee == "me") query = query.Where(t => t.AssigneeId == me.UserId());
            else if (assignee == "unassigned") query = query.Where(t => t.AssigneeId == null);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                var pattern = $"%{EscapeLike(term)}%";
                query = int.TryParse(term.TrimStart('#'), out var id)
                    ? query.Where(t => t.Id == id || EF.Functions.ILike(t.Title, pattern))
                    : query.Where(t => EF.Functions.ILike(t.Title, pattern) || EF.Functions.ILike(t.Description, pattern));
            }

            var list = await query
                // Open work first, the one due soonest on top.
                .OrderBy(t => t.Status == TicketStatus.Resolved || t.Status == TicketStatus.Closed)
                .ThenBy(t => t.DueAt)
                .Take(200)
                .Select(t => new TicketSummaryDto(
                    t.Id, t.Title, t.Category, t.Priority, t.Status,
                    new PersonDto(t.CreatedBy.Id, t.CreatedBy.Name),
                    t.Assignee == null ? null : new PersonDto(t.Assignee.Id, t.Assignee.Name),
                    t.CreatedAt, t.UpdatedAt, t.DueAt,
                    t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed && t.DueAt < now,
                    t.Comments.Count(c => !c.IsInternal)))
                .ToListAsync();

            return Results.Ok(list);
        })
        .WithSummary("List tickets")
        .WithDescription(
            "Users only see their own tickets, staff see all. Filters: `status`, `priority`, " +
            "`view` (`active` or `overdue`), `assignee` (`me` or `unassigned`) and `q` (text in the title " +
            "or description, or a ticket number like `#12`). Open tickets come first, the one due soonest on top. " +
            "At most 200 tickets.")
        .Produces<List<TicketSummaryDto>>();

        tickets.MapPost("", async (CreateTicketRequest req, HelpdeskDb db, ClaimsPrincipal me, TicketNotifier notify, TicketOutbox outbox) =>
        {
            var title = req.Title?.Trim() ?? "";
            var description = req.Description?.Trim() ?? "";
            var errors = new Dictionary<string, string[]>();
            if (title.Length is < 5 or > 150) errors["title"] = ["Title must be 5–150 characters."];
            if (description.Length is < 10 or > 5000) errors["description"] = ["Description must be 10–5000 characters."];
            if (!Enum.IsDefined(req.Category)) errors["category"] = ["Choose a category."];
            if (!Enum.IsDefined(req.Priority)) errors["priority"] = ["Choose a priority."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var now = DateTime.UtcNow;
            var ticket = new Ticket
            {
                Title = title,
                Description = description,
                Category = req.Category,
                Priority = req.Priority,
                CreatedById = me.UserId(),
                CreatedAt = now,
                UpdatedAt = now,
                DueAt = Sla.DueAt(now, req.Priority),
            };
            db.Tickets.Add(ticket);
            await outbox.SaveChangesAsync(() => [new(ticket.Id, TicketNotificationType.Created, ticket.CreatedById)]);
            await notify.TicketChanged(ticket.Id, ticket.CreatedById);
            return Results.Created($"/api/tickets/{ticket.Id}", new TicketCreatedDto(ticket.Id));
        })
        .WithSummary("Open a ticket")
        .WithDescription("The due date comes from the priority (the SLA).")
        .Produces<TicketCreatedDto>(StatusCodes.Status201Created)
        .ProducesValidationProblem();

        tickets.MapGet("/{id:int}", async (int id, HelpdeskDb db, ClaimsPrincipal me) =>
        {
            var ticket = await LoadVisible(db, me, id, tracking: false);
            return ticket is null ? Results.NotFound() : Results.Ok(ToDetail(ticket, me.IsStaff()));
        })
        .WithSummary("One ticket with its comments and history")
        .WithDescription("Internal notes are only shown to staff. Another user's ticket gives 404, so ticket numbers don't leak.")
        .Produces<TicketDetailDto>()
        .Produces(StatusCodes.Status404NotFound);

        tickets.MapPatch("/{id:int}", async (int id, UpdateTicketRequest req, HelpdeskDb db, ClaimsPrincipal me, TicketNotifier notify, TicketOutbox outbox) =>
        {
            var ticket = await LoadVisible(db, me, id, tracking: true);
            if (ticket is null) return Results.NotFound();

            var staff = me.IsStaff();
            if (!staff)
            {
                // The person who opened a ticket may only close it or reopen it.
                var allowed = req.Priority is null && req.AssigneeId is null && req.Unassign is not true
                    && req.Status is TicketStatus.Closed or TicketStatus.Open
                    && (req.Status != TicketStatus.Open || Sla.IsDone(ticket.Status));
                if (!allowed) return Results.Forbid();
            }

            var now = DateTime.UtcNow;
            var actor = await db.Users.SingleAsync(u => u.Id == me.UserId());
            void Log(string field, object? oldValue, object? newValue) =>
                ticket.Events.Add(new TicketEvent
                {
                    Actor = actor, Field = field, OldValue = oldValue?.ToString(), NewValue = newValue?.ToString(), CreatedAt = now,
                });

            var statusChanged = false;
            if (req.Status is { } status && status != ticket.Status)
            {
                statusChanged = true;
                Log("Status", ticket.Status, status);
                if (Sla.IsDone(status) && !Sla.IsDone(ticket.Status)) ticket.ResolvedAt = now;
                if (!Sla.IsDone(status)) ticket.ResolvedAt = null;
                ticket.Status = status;
            }

            if (req.Priority is { } priority && priority != ticket.Priority)
            {
                Log("Priority", ticket.Priority, priority);
                ticket.Priority = priority;
                ticket.DueAt = Sla.DueAt(ticket.CreatedAt, priority);
            }

            if (req.Unassign is true && ticket.AssigneeId is not null)
            {
                Log("Assignee", ticket.Assignee?.Name, null);
                ticket.AssigneeId = null;
                ticket.Assignee = null;
            }
            else if (req.AssigneeId is { } assigneeId && assigneeId != ticket.AssigneeId)
            {
                var agent = await db.Users.SingleOrDefaultAsync(u => u.Id == assigneeId && u.Role != Role.User);
                if (agent is null)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["assigneeId"] = ["Choose a support agent."] });
                Log("Assignee", ticket.Assignee?.Name, agent.Name);
                ticket.Assignee = agent;
            }

            ticket.UpdatedAt = now;
            // Only a status change sends an email; priority and assignee changes don't.
            await outbox.SaveChangesAsync(() => statusChanged
                ? [new(ticket.Id, TicketNotificationType.StatusChanged, actor.Id)]
                : []);
            await notify.TicketChanged(ticket.Id, ticket.CreatedById);
            return Results.Ok(ToDetail(ticket, staff));
        })
        .WithSummary("Change the status, priority or assignee")
        .WithDescription(
            "Send only the fields to change. Staff can change everything. The person who opened the ticket " +
            "can only close it, or reopen it after it was resolved or closed. Every change is kept in the history.")
        .Produces<TicketDetailDto>()
        .ProducesValidationProblem()
        .Produces(StatusCodes.Status403Forbidden)
        .Produces(StatusCodes.Status404NotFound);

        tickets.MapPost("/{id:int}/comments", async (int id, CreateCommentRequest req, HelpdeskDb db, ClaimsPrincipal me, TicketNotifier notify, TicketOutbox outbox) =>
        {
            var ticket = await LoadVisible(db, me, id, tracking: true);
            if (ticket is null) return Results.NotFound();

            var body = req.Body?.Trim() ?? "";
            if (body.Length is < 1 or > 5000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["body"] = ["Write a message (max 5000 characters)."] });

            var staff = me.IsStaff();
            if (req.IsInternal && !staff) return Results.Forbid();

            var now = DateTime.UtcNow;
            var author = await db.Users.SingleAsync(u => u.Id == me.UserId());
            var comment = new Comment { Author = author, Body = body, IsInternal = req.IsInternal, CreatedAt = now };
            ticket.Comments.Add(comment);

            // When support is waiting for the user and the user replies, the ticket goes back to work.
            if (!staff && ticket.Status == TicketStatus.Waiting)
            {
                ticket.Events.Add(new TicketEvent
                {
                    Actor = author, Field = "Status",
                    OldValue = nameof(TicketStatus.Waiting), NewValue = nameof(TicketStatus.InProgress), CreatedAt = now,
                });
                ticket.Status = TicketStatus.InProgress;
            }

            ticket.UpdatedAt = now;
            // Internal notes are for staff only and never send an email.
            await outbox.SaveChangesAsync(() => req.IsInternal
                ? []
                : [new(ticket.Id, TicketNotificationType.Replied, author.Id, comment.Id)]);
            // The owner can't see internal notes, so they aren't told about them.
            await notify.TicketChanged(ticket.Id, ticket.CreatedById, staffOnly: req.IsInternal);
            return Results.Created($"/api/tickets/{id}", ToDetail(ticket, staff));
        })
        .WithSummary("Add a comment or an internal note")
        .WithDescription("Only staff can add internal notes (`isInternal: true`). A reply from the user moves a Waiting ticket back to In progress.")
        .Produces<TicketDetailDto>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .Produces(StatusCodes.Status403Forbidden)
        .Produces(StatusCodes.Status404NotFound);

        app.MapGet("/api/agents", async (HelpdeskDb db) =>
            Results.Ok(await db.Users.AsNoTracking()
                .Where(u => u.Role != Role.User)
                .OrderBy(u => u.Name)
                .Select(u => new PersonDto(u.Id, u.Name))
                .ToListAsync()))
            .RequireAuthorization("Staff")
            .WithTags("Tickets")
            .WithSummary("Support agents and admins, for the assignee list")
            .Produces<List<PersonDto>>();
    }

    private static async Task<Ticket?> LoadVisible(HelpdeskDb db, ClaimsPrincipal me, int id, bool tracking)
    {
        var query = db.Tickets
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .Include(t => t.Comments).ThenInclude(c => c.Author)
            .Include(t => t.Events).ThenInclude(e => e.Actor)
            .AsSplitQuery();
        if (!tracking) query = query.AsNoTracking();

        var ticket = await query.SingleOrDefaultAsync(t => t.Id == id);
        // 404 (not 403) for other people's tickets, so ticket ids don't leak.
        if (ticket is null || (!me.IsStaff() && ticket.CreatedById != me.UserId())) return null;
        return ticket;
    }

    private static TicketDetailDto ToDetail(Ticket t, bool staff) => new(
        t.Id, t.Title, t.Description, t.Category, t.Priority, t.Status,
        new PersonDto(t.CreatedBy.Id, t.CreatedBy.Name),
        t.Assignee is null ? null : new PersonDto(t.Assignee.Id, t.Assignee.Name),
        t.CreatedAt, t.UpdatedAt, t.DueAt, t.ResolvedAt,
        Sla.IsOverdue(t.Status, t.DueAt, DateTime.UtcNow),
        t.Comments
            .Where(c => staff || !c.IsInternal)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new CommentDto(c.Id, new PersonDto(c.Author.Id, c.Author.Name), c.Body, c.IsInternal, c.CreatedAt))
            .ToList(),
        t.Events
            .OrderBy(e => e.CreatedAt)
            .Select(e => new EventDto(e.Id, new PersonDto(e.Actor.Id, e.Actor.Name), e.Field, e.OldValue, e.NewValue, e.CreatedAt))
            .ToList());

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
