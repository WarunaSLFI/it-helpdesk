using Azure.Messaging.ServiceBus;
using Helpdesk.Api.Messaging.Queue;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests;

/// <summary>The Service Bus queue keeps every field of a message, and is picked only when a namespace is set.</summary>
public class ServiceBusQueueTests
{
    [Fact]
    public void A_message_keeps_its_id_type_body_and_request_id_on_the_way_to_Service_Bus()
    {
        var sent = ServiceBusQueue.ToServiceBus(new QueueMessage("42", "TicketNotification", """{"ticketId":7}""", "req-1"));

        Assert.Equal("42", sent.MessageId);
        Assert.Equal("TicketNotification", sent.Subject);
        Assert.Equal("req-1", sent.CorrelationId);
        Assert.Equal("application/json", sent.ContentType);
        Assert.Equal("""{"ticketId":7}""", sent.Body.ToString());
    }

    [Fact]
    public void A_received_message_is_read_back_with_its_delivery_count()
    {
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("""{"ticketId":7}"""),
            messageId: "42", correlationId: "req-1", subject: "TicketNotification", deliveryCount: 3);

        var received = ServiceBusQueue.ToReceived(message);

        Assert.Equal(new QueueMessage("42", "TicketNotification", """{"ticketId":7}""", "req-1"), received.Message);
        Assert.Equal(3, received.DeliveryCount);
    }

    [Fact]
    public async Task Without_a_namespace_the_in_memory_queue_is_used()
    {
        var app = new HelpdeskFactory();
        try
        {
            Assert.IsType<InMemoryQueue>(app.Services.GetRequiredService<IMessageQueue>());
            Assert.IsType<InMemoryQueue>(app.Services.GetRequiredService<IQueueConsumer>());
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task With_a_namespace_Service_Bus_is_used()
    {
        var app = new ServiceBusConfiguredFactory();
        try
        {
            var queue = Assert.IsType<ServiceBusQueue>(app.Services.GetRequiredService<IMessageQueue>());
            Assert.Same(queue, app.Services.GetRequiredService<IQueueConsumer>());
            Assert.Equal("helpdesk-test.servicebus.windows.net", app.Services.GetRequiredService<ServiceBusClient>().FullyQualifiedNamespace);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    /// <summary>Configured for Service Bus, with the background services off, so nothing tries to connect.</summary>
    private class ServiceBusConfiguredFactory : HelpdeskFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Messaging:BackgroundServices", "false");
            builder.UseSetting("Messaging:ServiceBus:Namespace", "helpdesk-test.servicebus.windows.net");
        }
    }
}
