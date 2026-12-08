using Helpdesk.Api.Data;

namespace Helpdesk.Api.Messaging.Outbox;

/// <summary>Saves a ticket change together with the notifications about it, in one database transaction.</summary>
public class TicketOutbox(HelpdeskDb db, OutboxSignal signal, IHttpContextAccessor http)
{
    /// <summary>
    /// Saves the pending changes, then adds the notifications (built after the first save, so new ids exist)
    /// and commits both at once. If anything fails, nothing is saved: no ticket without its email, no email without its ticket.
    /// </summary>
    public async Task SaveChangesAsync(Func<IEnumerable<TicketNotification>> notifications, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);

        var requestId = http.HttpContext?.TraceIdentifier;
        var added = 0;
        foreach (var n in notifications())
        {
            db.OutboxMessages.Add(OutboxMessage.For(n, requestId));
            added++;
        }
        if (added > 0) await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);
        // Only after the commit: the dispatcher can't see uncommitted rows.
        if (added > 0) signal.Wake();
    }
}
