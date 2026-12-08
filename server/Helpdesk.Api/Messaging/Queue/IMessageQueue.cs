namespace Helpdesk.Api.Messaging.Queue;

/// <summary>A message on its way to the queue.</summary>
/// <param name="MessageId">Unique id. The outbox row id, so a message sent twice can be recognised.</param>
/// <param name="Type">What the body holds, e.g. "TicketNotification".</param>
/// <param name="Body">JSON. Kept small: ids, not data.</param>
/// <param name="CorrelationId">The request id of the API call that caused the message, for the logs.</param>
public record QueueMessage(string MessageId, string Type, string Body, string? CorrelationId);

/// <summary>A message taken off the queue.</summary>
/// <param name="DeliveryCount">1 on the first try, 2 on the first retry, and so on.</param>
public record ReceivedMessage(QueueMessage Message, int DeliveryCount);

/// <summary>Puts messages on the queue. In-memory locally, Azure Service Bus in the cloud.</summary>
public interface IMessageQueue
{
    Task SendAsync(QueueMessage message, CancellationToken ct = default);
}

/// <summary>
/// Takes messages off the queue and hands them to a handler, one at a time.
/// If the handler throws, the message is tried again later. After too many tries, or when the handler
/// throws <see cref="PermanentMessageFailure"/>, it is moved to the dead-letter queue instead.
/// </summary>
public interface IQueueConsumer
{
    Task ConsumeAsync(Func<ReceivedMessage, CancellationToken, Task> handler, CancellationToken ct);
}

/// <summary>Thrown by a handler when retrying can never help (e.g. the body can't be read).</summary>
public class PermanentMessageFailure(string reason, Exception? inner = null) : Exception(reason, inner);
