using System.Text.Json;
using Helpdesk.Api.Messaging.Queue;

namespace Helpdesk.Api.Messaging.Email;

/// <summary>Handles one queue message: reads it, writes the emails and sends them.</summary>
public class TicketEmailHandler(IServiceScopeFactory scopes, ILogger<TicketEmailHandler> logger)
{
    public async Task HandleAsync(ReceivedMessage received, CancellationToken ct)
    {
        var message = received.Message;
        // The request id of the API call that caused this, so its log lines can be found together.
        using var _ = logger.BeginScope(new Dictionary<string, object?>
        {
            ["RequestId"] = message.CorrelationId,
            ["MessageId"] = message.MessageId,
            ["DeliveryCount"] = received.DeliveryCount,
        });

        if (message.Type != TicketNotification.MessageType)
            throw new PermanentMessageFailure($"Unknown message type '{message.Type}'.");

        TicketNotification? notification;
        try
        {
            notification = TicketNotification.FromJson(message.Body);
        }
        catch (JsonException ex)
        {
            throw new PermanentMessageFailure("The message body is not a ticket notification.", ex);
        }
        if (notification is null) throw new PermanentMessageFailure("The message body is empty.");

        await using var scope = scopes.CreateAsyncScope();
        var composer = scope.ServiceProvider.GetRequiredService<TicketEmailComposer>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();

        var emails = await composer.ComposeAsync(notification, ct);
        foreach (var email in emails) await sender.SendAsync(email, ct);

        logger.LogInformation("Ticket {TicketId} {NotificationType}: {EmailCount} email(s) sent",
            notification.TicketId, notification.Type, emails.Count);
    }
}
