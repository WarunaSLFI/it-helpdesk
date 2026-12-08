using Azure.Identity;
using Azure.Messaging.ServiceBus;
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

        // The queue: Azure Service Bus when a namespace is set (on Azure), otherwise in memory
        // (locally, in tests and on Railway). Either way one object both sends and receives.
        var serviceBus = config.GetSection($"{MessagingOptions.Section}:ServiceBus").Get<ServiceBusSettings>();
        if (!string.IsNullOrWhiteSpace(serviceBus?.Namespace))
        {
            // DefaultAzureCredential: the managed identity on Azure, your `az login` on a laptop.
            services.AddSingleton(_ => new ServiceBusClient(serviceBus.Namespace, new DefaultAzureCredential()));
            services.AddSingleton<ServiceBusQueue>();
            services.AddSingleton<IMessageQueue>(sp => sp.GetRequiredService<ServiceBusQueue>());
            services.AddSingleton<IQueueConsumer>(sp => sp.GetRequiredService<ServiceBusQueue>());
        }
        else
        {
            services.AddSingleton<InMemoryQueue>();
            services.AddSingleton<IMessageQueue>(sp => sp.GetRequiredService<InMemoryQueue>());
            services.AddSingleton<IQueueConsumer>(sp => sp.GetRequiredService<InMemoryQueue>());
        }

        services.AddSingleton<IEmailSender, LogEmailSender>();
        services.AddScoped<TicketEmailComposer>();
        services.AddSingleton<TicketEmailHandler>();
        services.AddHostedService<EmailWorker>();
        return services;
    }
}
