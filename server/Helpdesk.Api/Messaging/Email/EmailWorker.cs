using Helpdesk.Api.Messaging.Queue;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Email;

/// <summary>Runs in the background for the app's whole life: takes messages off the queue and sends the emails.</summary>
public class EmailWorker(IQueueConsumer queue, TicketEmailHandler handler, IOptions<MessagingOptions> options) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        options.Value.BackgroundServices
            ? queue.ConsumeAsync(handler.HandleAsync, stoppingToken)
            : Task.CompletedTask;
}
