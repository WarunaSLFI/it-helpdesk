using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Email;

/// <summary>
/// Decides who gets an email for a ticket change, and writes it, from the current data in the database.
/// <list type="bullet">
/// <item>New ticket: the person who opened it gets a confirmation.</item>
/// <item>Reply from support: the person who opened the ticket. Reply from that person: the assigned agent.</item>
/// <item>Status change: the person who opened the ticket, unless they made the change themselves.</item>
/// </list>
/// Internal notes never cause an email. Subjects carry no ticket text, because the log-only sender logs them.
/// </summary>
public class TicketEmailComposer(HelpdeskDb db, IOptions<EmailOptions> options)
{
    public async Task<IReadOnlyList<EmailMessage>> ComposeAsync(TicketNotification n, CancellationToken ct = default)
    {
        var ticket = await db.Tickets.AsNoTracking()
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .SingleOrDefaultAsync(t => t.Id == n.TicketId, ct);
        if (ticket is null) return [];

        var owner = ticket.CreatedBy;
        switch (n.Type)
        {
            case TicketNotificationType.Created:
                return [Email(owner, ticket, "received",
                    $"We got your ticket \"{ticket.Title}\" ({ticket.Priority} priority).\n" +
                    $"Support aims to solve it by {ticket.DueAt:yyyy-MM-dd HH:mm} UTC.")];

            case TicketNotificationType.Replied:
                var comment = await db.Comments.AsNoTracking().Include(c => c.Author)
                    .SingleOrDefaultAsync(c => c.Id == n.CommentId && c.TicketId == ticket.Id, ct);
                if (comment is null || comment.IsInternal) return [];

                var to = comment.AuthorId == owner.Id ? ticket.Assignee : owner;
                if (to is null || to.Id == comment.AuthorId) return [];
                return [Email(to, ticket, "new reply",
                    $"{comment.Author.Name} wrote on \"{ticket.Title}\":\n\n{comment.Body}")];

            case TicketNotificationType.StatusChanged:
                if (n.ActorId == owner.Id) return [];
                return [Email(owner, ticket, $"now {StatusText(ticket.Status)}",
                    $"Your ticket \"{ticket.Title}\" is now {StatusText(ticket.Status)}.")];

            default:
                return [];
        }
    }

    private EmailMessage Email(User to, Ticket ticket, string what, string text)
    {
        var link = string.IsNullOrWhiteSpace(options.Value.AppUrl)
            ? ""
            : $"\n\nOpen the ticket: {options.Value.AppUrl.TrimEnd('/')}/tickets/{ticket.Id}";
        return new EmailMessage(
            to.Email,
            $"IT Helpdesk: ticket #{ticket.Id} {what}",
            $"Hi {to.Name},\n\n{text}{link}\n\n– IT Helpdesk");
    }

    public static string StatusText(TicketStatus status) => status switch
    {
        TicketStatus.InProgress => "in progress",
        TicketStatus.Waiting => "waiting for your reply",
        _ => status.ToString().ToLowerInvariant(),
    };
}
