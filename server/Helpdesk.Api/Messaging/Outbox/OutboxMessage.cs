namespace Helpdesk.Api.Messaging.Outbox;

/// <summary>
/// A message waiting to be put on the queue. It is saved in the same database transaction as the
/// ticket change it is about, so either both are saved or neither is. The dispatcher sends it later.
/// </summary>
public class OutboxMessage
{
    public long Id { get; set; }
    public required string Type { get; set; }
    /// <summary>JSON, e.g. a <see cref="TicketNotification"/>.</summary>
    public required string Payload { get; set; }
    /// <summary>The request id of the API call that wrote it, carried on to the queue and the worker's logs.</summary>
    public string? RequestId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>When it was put on the queue. Null while still waiting.</summary>
    public DateTime? SentAt { get; set; }

    /// <summary>Failed tries to put it on the queue.</summary>
    public int Attempts { get; set; }
    /// <summary>Not tried again before this time (grows after each failure).</summary>
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public string? LastError { get; set; }

    public static OutboxMessage For(TicketNotification notification, string? requestId) => new()
    {
        Type = TicketNotification.MessageType,
        Payload = notification.ToJson(),
        RequestId = requestId,
    };
}
