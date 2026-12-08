using System.Net.Http.Json;
using Helpdesk.Api.Messaging;
using Helpdesk.Api.Messaging.Email;
using Helpdesk.Api.Messaging.Queue;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests;

/// <summary>Who gets which email when the worker handles a ticket notification.</summary>
public class TicketEmailTests(MessagingFactory app) : IClassFixture<MessagingFactory>
{
    private TicketEmailHandler Handler => app.Services.GetRequiredService<TicketEmailHandler>();

    /// <summary>Handles one notification and returns the emails it sent.</summary>
    private async Task<List<EmailMessage>> Handle(TicketNotification n, string? body = null)
    {
        app.Emails.Sent.Clear();
        var message = new QueueMessage("test", TicketNotification.MessageType, body ?? n.ToJson(), "req-1");
        await Handler.HandleAsync(new ReceivedMessage(message, 1), CancellationToken.None);
        return [.. app.Emails.Sent];
    }

    [Fact]
    public async Task A_new_ticket_sends_a_confirmation_to_the_person_who_opened_it()
    {
        var user = await app.RegisterNewUser("Maria");
        var (userId, email) = await MessagingFactory.Me(user);
        var ticketId = await MessagingFactory.CreateTicket(user);

        var sent = Assert.Single(await Handle(new(ticketId, TicketNotificationType.Created, userId)));

        Assert.Equal(email, sent.To);
        Assert.Equal($"IT Helpdesk: ticket #{ticketId} received", sent.Subject);
        Assert.Contains("Hi Maria", sent.Body);
        Assert.Contains("Laptop does not start", sent.Body);
        Assert.Contains($"https://helpdesk.example/tickets/{ticketId}", sent.Body);
    }

    [Fact]
    public async Task A_reply_from_support_is_emailed_to_the_person_who_opened_the_ticket()
    {
        var user = await app.RegisterNewUser();
        var (_, email) = await MessagingFactory.Me(user);
        var ticketId = await MessagingFactory.CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var (agentId, _) = await MessagingFactory.Me(agent);
        var commentId = await MessagingFactory.Comment(agent, ticketId, "Please hold the power button for 10 seconds.");

        var sent = Assert.Single(await Handle(new(ticketId, TicketNotificationType.Replied, agentId, commentId)));

        Assert.Equal(email, sent.To);
        Assert.Contains("Please hold the power button", sent.Body);
    }

    [Fact]
    public async Task A_reply_from_the_user_is_emailed_to_the_assigned_agent_only()
    {
        var user = await app.RegisterNewUser();
        var (userId, _) = await MessagingFactory.Me(user);
        var ticketId = await MessagingFactory.CreateTicket(user);
        var commentId = await MessagingFactory.Comment(user, ticketId, "Any news?");

        // Nobody is assigned yet: nobody to tell.
        Assert.Empty(await Handle(new(ticketId, TicketNotificationType.Replied, userId, commentId)));

        var agent = await app.LoginAsDemo("Agent");
        var (agentId, agentEmail) = await MessagingFactory.Me(agent);
        (await agent.PatchAsJsonAsync($"/api/tickets/{ticketId}", new { assigneeId = agentId }, HelpdeskFactory.Json)).EnsureSuccessStatusCode();

        var sent = Assert.Single(await Handle(new(ticketId, TicketNotificationType.Replied, userId, commentId)));
        Assert.Equal(agentEmail, sent.To);
    }

    [Fact]
    public async Task Internal_notes_never_send_an_email()
    {
        var user = await app.RegisterNewUser();
        var ticketId = await MessagingFactory.CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var (agentId, _) = await MessagingFactory.Me(agent);
        var noteId = await MessagingFactory.Comment(agent, ticketId, "User seems confused, call them.", isInternal: true);

        Assert.Empty(await Handle(new(ticketId, TicketNotificationType.Replied, agentId, noteId)));
    }

    [Fact]
    public async Task A_status_change_by_support_is_emailed_but_not_one_the_user_made()
    {
        var user = await app.RegisterNewUser();
        var (userId, email) = await MessagingFactory.Me(user);
        var ticketId = await MessagingFactory.CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var (agentId, _) = await MessagingFactory.Me(agent);
        (await agent.PatchAsJsonAsync($"/api/tickets/{ticketId}", new { status = "Waiting" }, HelpdeskFactory.Json)).EnsureSuccessStatusCode();

        var sent = Assert.Single(await Handle(new(ticketId, TicketNotificationType.StatusChanged, agentId)));
        Assert.Equal(email, sent.To);
        Assert.Equal($"IT Helpdesk: ticket #{ticketId} now waiting for your reply", sent.Subject);

        Assert.Empty(await Handle(new(ticketId, TicketNotificationType.StatusChanged, userId)));
    }

    [Fact]
    public async Task A_ticket_that_no_longer_exists_sends_nothing()
    {
        Assert.Empty(await Handle(new(999_999, TicketNotificationType.Created, 1)));
    }

    [Fact]
    public async Task An_unreadable_message_is_a_permanent_failure()
    {
        await Assert.ThrowsAsync<PermanentMessageFailure>(() =>
            Handle(new(1, TicketNotificationType.Created, 1), body: "not json"));
    }

    [Theory]
    [InlineData("jane.doe@example.com", "j***@example.com")]
    [InlineData("a@b.c", "a***@b.c")]
    [InlineData("no-at-sign", "***")]
    public void The_log_only_sender_masks_the_address(string address, string masked)
    {
        Assert.Equal(masked, LogEmailSender.Mask(address));
    }
}
