using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Outbox;

/// <summary>Runs in the background: publishes outbox rows when woken up, and every poll interval as a safety net.</summary>
public class OutboxDispatcher(
    OutboxPublisher publisher, OutboxSignal signal, IOptions<MessagingOptions> options, ILogger<OutboxDispatcher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.BackgroundServices) return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // A full batch means there may be more waiting.
                while (await publisher.PublishPendingAsync(stoppingToken) == settings.OutboxBatchSize) { }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // E.g. the database is unreachable for a moment. The rows stay in the outbox; try again later.
                logger.LogError(ex, "Outbox pass failed");
            }

            try
            {
                await signal.WaitAsync(settings.OutboxPollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
