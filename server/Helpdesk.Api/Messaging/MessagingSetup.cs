using Helpdesk.Api.Messaging.Email;
using Helpdesk.Api.Messaging.Queue;

namespace Helpdesk.Api.Messaging;

public static class MessagingSetup
{
    /// <summary>Ticket emails: queue, email sender and the background worker.</summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<MessagingOptions>(config.GetSection(MessagingOptions.Section));
        services.Configure<EmailOptions>(config.GetSection(EmailOptions.Section));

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
