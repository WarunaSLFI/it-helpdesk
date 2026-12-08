using Helpdesk.Api.Messaging.Email;
using Helpdesk.Api.Messaging.Outbox;
using Helpdesk.Api.Messaging.Queue;

namespace Helpdesk.Api.Messaging;

public static class MessagingSetup
{
    /// <summary>Ticket emails: outbox, queue, email sender and the background services.</summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MessagingOptions>(config.GetSection(MessagingOptions.Section));
        services.Configure<EmailOptions>(config.GetSection(EmailOptions.Section));

        // Outbox: rows saved with the ticket change, moved to the queue by the dispatcher.
        services.AddHttpContextAccessor();
        services.AddScoped<TicketOutbox>();
        services.AddSingleton<OutboxSignal>();
        services.AddSingleton<OutboxPublisher>();
        services.AddHostedService<OutboxDispatcher>();

        // One in-memory queue that both sends and receives.
        services.AddSingleton<InMemoryQueue>();
        services.AddSingleton<IMessageQueue>(sp => sp.GetRequiredService<InMemoryQueue>());
        services.AddSingleton<IQueueConsumer>(sp => sp.GetRequiredService<InMemoryQueue>());

        services.AddSingleton<IEmailSender, LogEmailSender>();
        services.AddScoped<TicketEmailComposer>();
        services.AddSingleton<TicketEmailHandler>();
        services.AddHostedService<EmailWorker>();
        return services;
    }
}
