using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Helpdesk.Api.Data;
using Helpdesk.Api.Messaging;
using Helpdesk.Api.Messaging.Email;
using Helpdesk.Api.Messaging.Outbox;
using Helpdesk.Api.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Helpdesk.Tests;

/// <summary>The API saves each ticket change and its notification together, in one transaction.</summary>
public class OutboxTests(MessagingFactory app) : IClassFixture<MessagingFactory>
{
    private async Task<List<(OutboxMessage Row, TicketNotification Notification)>> Rows(int ticketId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<HelpdeskDb>().OutboxMessages.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
        return [.. rows.Select(r => (r, TicketNotification.FromJson(r.Payload)!)).Where(x => x.Item2.TicketId == ticketId)];
    }

    [Fact]
    public async Task A_new_ticket_writes_an_outbox_row_with_ids_only_and_the_request_id()
    {
        var user = await app.RegisterNewUser();
        var (userId, email) = await MessagingFactory.Me(user);
        var res = await user.PostAsJsonAsync("/api/tickets", new
        {
            title = "Secret project laptop",
            description = "Contains the new budget, please be careful.",
            category = "Hardware",
            priority = "Low",
        }, HelpdeskFactory.Json);
        res.EnsureSuccessStatusCode();
        var ticketId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var (row, n) = Assert.Single(await Rows(ticketId));
        Assert.Equal(new TicketNotification(ticketId, TicketNotificationType.Created, userId), n);
        Assert.Equal(Assert.Single(res.Headers.GetValues(RequestLogging.Header)), row.RequestId);
        Assert.Null(row.SentAt);
        // Only ids: no ticket text or email address in the message.
        Assert.DoesNotContain("Secret", row.Payload);
        Assert.DoesNotContain(email, row.Payload);
    }

    [Fact]
    public async Task A_reply_writes_a_row_but_an_internal_note_does_not()
    {
        var user = await app.RegisterNewUser();
        var ticketId = await MessagingFactory.CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var (agentId, _) = await MessagingFactory.Me(agent);

        await MessagingFactory.Comment(agent, ticketId, "Internal: check warranty", isInternal: true);
        var replyId = await MessagingFactory.Comment(agent, ticketId, "We are on it.");

        var rows = await Rows(ticketId);
        Assert.Equal(2, rows.Count); // Created + the reply
        Assert.Equal(new TicketNotification(ticketId, TicketNotificationType.Replied, agentId, replyId), rows[1].Notification);
    }

    [Fact]
    public async Task A_status_change_writes_a_row_but_a_priority_change_does_not()
    {
        var user = await app.RegisterNewUser();
        var ticketId = await MessagingFactory.CreateTicket(user);
        var agent = await app.LoginAsDemo("Agent");
        var (agentId, _) = await MessagingFactory.Me(agent);

        (await agent.PatchAsJsonAsync($"/api/tickets/{ticketId}", new { priority = "Urgent" }, HelpdeskFactory.Json)).EnsureSuccessStatusCode();
        (await agent.PatchAsJsonAsync($"/api/tickets/{ticketId}", new { status = "InProgress" }, HelpdeskFactory.Json)).EnsureSuccessStatusCode();

        var rows = await Rows(ticketId);
        Assert.Equal(2, rows.Count); // Created + the status change
        Assert.Equal(new TicketNotification(ticketId, TicketNotificationType.StatusChanged, agentId), rows[1].Notification);
    }

    [Fact]
    public async Task If_the_outbox_row_cannot_be_saved_the_ticket_is_not_saved_either()
    {
        var user = await app.RegisterNewUser();
        const string title = "Should never be saved";

        // Break the outbox on purpose: the second insert of the transaction will fail.
        await RenameOutboxTable("OutboxMessages", "OutboxMessages_hidden");
        try
        {
            var res = await user.PostAsJsonAsync("/api/tickets",
                new { title, description = "The outbox table is missing.", category = "Other", priority = "Low" }, HelpdeskFactory.Json);
            Assert.Equal(HttpStatusCode.InternalServerError, res.StatusCode);
        }
        finally
        {
            await RenameOutboxTable("OutboxMessages_hidden", "OutboxMessages");
        }

        await using var scope = app.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<HelpdeskDb>().Tickets.AnyAsync(t => t.Title == title));
    }

    private async Task RenameOutboxTable(string from, string to)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDb>();
        await db.Database.ExecuteSqlRawAsync($"""ALTER TABLE {HelpdeskDb.Schema}."{from}" RENAME TO "{to}" """);
    }
}

/// <summary>An app on a chosen database, with its background services on or off and its logs captured.</summary>
public class AppInstance(string connectionString, bool backgroundServices, bool dropDatabase)
    : MessagingFactory(connectionString, backgroundServices)
{
    public CapturingLoggerProvider Logs { get; } = new();

    protected override bool DropDatabaseOnDispose => dropDatabase;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }
}

/// <summary>The whole path with the background services running: API → outbox → queue → worker → email.</summary>
public class OutboxFlowTests
{
    private static async Task<bool> Eventually(Func<bool> check)
    {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < until)
        {
            if (check()) return true;
            await Task.Delay(50);
        }
        return check();
    }

    [Fact]
    public async Task Emails_are_sent_in_the_background_and_the_worker_logs_the_request_id()
    {
        var app = new AppInstance(HelpdeskFactory.NewDatabaseConnectionString(), backgroundServices: true, dropDatabase: true);
        try
        {
            var user = await app.RegisterNewUser();
            var res = await user.PostAsJsonAsync("/api/tickets",
                new { title = "VPN keeps dropping", description = "Every ten minutes or so.", category = "Network", priority = "High" },
                HelpdeskFactory.Json);
            res.EnsureSuccessStatusCode();
            var ticketId = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
            var requestId = Assert.Single(res.Headers.GetValues(RequestLogging.Header));

            Assert.True(await Eventually(() => app.Emails.Sent.Any(e => e.Subject == $"IT Helpdesk: ticket #{ticketId} received")));
            Assert.Contains(app.Logs.Entries, e =>
                e.Category == typeof(TicketEmailHandler).FullName && e.Field("RequestId") == requestId && e.Field("TicketId") == ticketId.ToString());
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task Emails_still_go_out_after_a_crash_before_the_message_reached_the_queue()
    {
        var database = HelpdeskFactory.NewDatabaseConnectionString();
        int ticketId;

        // 1) The ticket is saved, then the app "crashes" before the dispatcher could put the message on the queue.
        var before = new AppInstance(database, backgroundServices: false, dropDatabase: false);
        try
        {
            var user = await before.RegisterNewUser();
            ticketId = await MessagingFactory.CreateTicket(user, "Monitor flickers");

            await using var scope = before.Services.CreateAsyncScope();
            var row = await scope.ServiceProvider.GetRequiredService<HelpdeskDb>().OutboxMessages.AsNoTracking().SingleAsync();
            Assert.Null(row.SentAt);
            Assert.Empty(before.Queue.Sent);
            Assert.Empty(before.Emails.Sent);
        }
        finally
        {
            await before.DisposeAsync();
        }

        // 2) The app starts again on the same database: the waiting row is picked up and the email goes out.
        var after = new AppInstance(database, backgroundServices: true, dropDatabase: true);
        try
        {
            _ = after.Server; // start the app
            Assert.True(await Eventually(() => after.Emails.Sent.Any(e => e.Subject == $"IT Helpdesk: ticket #{ticketId} received")));

            await using var scope = after.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HelpdeskDb>();
            Assert.True(await Eventually(() => db.OutboxMessages.AsNoTracking().All(m => m.SentAt != null)));
            Assert.Single(after.Emails.Sent);
        }
        finally
        {
            await after.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_message_the_worker_keeps_failing_on_ends_in_the_dead_letter_queue()
    {
        var app = new AppInstance(HelpdeskFactory.NewDatabaseConnectionString(), backgroundServices: true, dropDatabase: true);
        try
        {
            app.Emails.FailWith = new IOException("SMTP server down");
            var user = await app.RegisterNewUser();
            var ticketId = await MessagingFactory.CreateTicket(user);

            var queue = app.Services.GetRequiredService<Helpdesk.Api.Messaging.Queue.InMemoryQueue>();
            Assert.True(await Eventually(() => !queue.DeadLetters.IsEmpty));

            var (message, reason) = Assert.Single(queue.DeadLetters);
            Assert.Equal(ticketId, TicketNotification.FromJson(message.Body)!.TicketId);
            Assert.Contains("Failed 5 times", reason);
            Assert.Contains("SMTP server down", reason);
            Assert.Empty(app.Emails.Sent);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }
}
