using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Queue;

/// <summary>
/// The queue on Azure Service Bus. Unlike the in-memory queue, messages survive app restarts and are
/// kept until handled. Retries and the dead-letter queue follow the same <see cref="MessageOutcome"/> rules,
/// and Service Bus itself also dead-letters after the queue's max delivery count (5, set in Terraform).
/// </summary>
public sealed class ServiceBusQueue : IMessageQueue, IQueueConsumer, IAsyncDisposable
{
    // Service Bus keeps dead-letter reasons short.
    private const int MaxReasonLength = 1000;
    // The worker holds the message lock while it waits; the lock lasts 1 minute.
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);

    private readonly ServiceBusClient _client;
    private readonly ServiceBusSender _sender;
    private readonly MessagingOptions _options;
    private readonly ILogger<ServiceBusQueue> _logger;

    public ServiceBusQueue(ServiceBusClient client, IOptions<MessagingOptions> options, ILogger<ServiceBusQueue> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
        _sender = client.CreateSender(_options.ServiceBus.QueueName);
    }

    public Task SendAsync(QueueMessage message, CancellationToken ct = default) =>
        _sender.SendMessageAsync(ToServiceBus(message), ct);

    public async Task ConsumeAsync(Func<ReceivedMessage, CancellationToken, Task> handler, CancellationToken ct)
    {
        await using var processor = _client.CreateProcessor(_options.ServiceBus.QueueName, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false, // we decide: complete, retry or dead-letter
            MaxConcurrentCalls = 1,
        });

        processor.ProcessMessageAsync += args => HandleAsync(args, handler);
        processor.ProcessErrorAsync += args =>
        {
            _logger.LogWarning(args.Exception, "Service Bus error ({ErrorSource}) on {EntityPath}", args.ErrorSource, args.EntityPath);
            return Task.CompletedTask;
        };

        _logger.LogInformation("Reading messages from Service Bus queue {QueueName}", _options.ServiceBus.QueueName);
        await processor.StartProcessingAsync(ct);
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            // The app is stopping.
        }
        await processor.StopProcessingAsync(CancellationToken.None);
    }

    private async Task HandleAsync(ProcessMessageEventArgs args, Func<ReceivedMessage, CancellationToken, Task> handler)
    {
        var received = ToReceived(args.Message);
        var outcome = await MessageOutcome.RunAsync(handler, received, _options.MaxDeliveryCount, args.CancellationToken);
        switch (outcome)
        {
            case MessageOutcome.Completed:
                await args.CompleteMessageAsync(args.Message);
                break;

            case MessageOutcome.DeadLetter dead:
                _logger.LogError("Message {MessageId} ({MessageType}) moved to the dead-letter queue: {Reason}",
                    received.Message.MessageId, received.Message.Type, dead.Reason);
                await args.DeadLetterMessageAsync(args.Message, Truncate(dead.Reason), "See the app logs for this message id.");
                break;

            case MessageOutcome.Retry retry:
                var delay = _options.RetryDelay < MaxRetryDelay ? _options.RetryDelay : MaxRetryDelay;
                _logger.LogWarning(retry.Error, "Message {MessageId} failed on try {DeliveryCount}, trying again in {RetryDelay}",
                    received.Message.MessageId, received.DeliveryCount, delay);
                // Wait a little before giving it back, so a short outage isn't used up by 5 instant retries.
                await Task.Delay(delay, args.CancellationToken);
                await args.AbandonMessageAsync(args.Message);
                break;
        }
    }

    public static ServiceBusMessage ToServiceBus(QueueMessage message) => new(BinaryData.FromString(message.Body))
    {
        MessageId = message.MessageId,
        Subject = message.Type,
        CorrelationId = message.CorrelationId,
        ContentType = "application/json",
    };

    public static ReceivedMessage ToReceived(ServiceBusReceivedMessage message) => new(
        new QueueMessage(message.MessageId, message.Subject ?? "", message.Body.ToString(), message.CorrelationId),
        message.DeliveryCount);

    private static string Truncate(string text) => text.Length <= MaxReasonLength ? text : text[..MaxReasonLength];

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}
