using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Queue;

/// <summary>
/// A queue inside the app's own memory, for local development, tests and the Railway demo.
/// It behaves like Service Bus where it matters for the code: a failed message is retried,
/// and after <see cref="MessagingOptions.MaxDeliveryCount"/> tries it goes to the dead-letter list.
/// Messages are lost if the app stops, so it is not meant for production.
/// </summary>
public sealed class InMemoryQueue(IOptions<MessagingOptions> options, ILogger<InMemoryQueue> logger)
    : IMessageQueue, IQueueConsumer
{
    private readonly Channel<ReceivedMessage> _channel = Channel.CreateUnbounded<ReceivedMessage>();
    private readonly MessagingOptions _options = options.Value;

    /// <summary>Messages that could not be handled, with the reason. Service Bus keeps these in its dead-letter queue.</summary>
    public ConcurrentQueue<(QueueMessage Message, string Reason)> DeadLetters { get; } = new();

    public Task SendAsync(QueueMessage message, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(new ReceivedMessage(message, 1), ct).AsTask();

    public async Task ConsumeAsync(Func<ReceivedMessage, CancellationToken, Task> handler, CancellationToken ct)
    {
        await foreach (var received in _channel.Reader.ReadAllAsync(ct))
        {
            try
            {
                await handler(received, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (PermanentMessageFailure ex)
            {
                DeadLetter(received, ex.Message);
            }
            catch (Exception ex)
            {
                if (received.DeliveryCount >= _options.MaxDeliveryCount)
                {
                    DeadLetter(received, $"Failed {received.DeliveryCount} times. Last error: {ex.GetType().Name}: {ex.Message}");
                    continue;
                }

                logger.LogWarning(ex, "Message {MessageId} failed on try {DeliveryCount}, trying again in {RetryDelay}",
                    received.Message.MessageId, received.DeliveryCount, _options.RetryDelay);
                _ = RetryLater(received with { DeliveryCount = received.DeliveryCount + 1 }, ct);
            }
        }
    }

    private async Task RetryLater(ReceivedMessage message, CancellationToken ct)
    {
        try
        {
            await Task.Delay(_options.RetryDelay, ct);
            await _channel.Writer.WriteAsync(message, ct);
        }
        catch (OperationCanceledException)
        {
            // The app is stopping. In memory, the message is lost: that is the trade-off of this queue.
        }
    }

    private void DeadLetter(ReceivedMessage received, string reason)
    {
        DeadLetters.Enqueue((received.Message, reason));
        logger.LogError("Message {MessageId} ({MessageType}) moved to the dead-letter queue: {Reason}",
            received.Message.MessageId, received.Message.Type, reason);
    }
}
