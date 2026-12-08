using Helpdesk.Api.Data;
using Helpdesk.Api.Messaging;
using Helpdesk.Api.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.Tests;

/// <summary>The dispatcher moves outbox rows to the queue, marks them as sent, and retries when the queue is down.</summary>
public class OutboxPublisherTests(MessagingFactory app) : IClassFixture<MessagingFactory>
{
    private OutboxPublisher Publisher => app.Services.GetRequiredService<OutboxPublisher>();

    private async Task<T> WithDb<T>(Func<HelpdeskDb, Task<T>> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<HelpdeskDb>());
    }

    private async Task<long> AddRow(int ticketId, string requestId = "req-1") => await WithDb(async db =>
    {
        var row = OutboxMessage.For(new TicketNotification(ticketId, TicketNotificationType.Created, 1), requestId);
        db.OutboxMessages.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    });

    private Task<OutboxMessage> Row(long id) => WithDb(db => db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id));

    /// <summary>Starts every test with an empty outbox and a working queue.</summary>
    private async Task Reset()
    {
        app.Queue.FailWith = null;
        app.Queue.Sent.Clear();
        await WithDb(db => db.OutboxMessages.ExecuteDeleteAsync());
    }

    [Fact]
    public async Task Waiting_rows_are_put_on_the_queue_in_order_and_marked_as_sent()
    {
        await Reset();
        var first = await AddRow(1, "req-a");
        var second = await AddRow(2, "req-b");

        Assert.Equal(2, await Publisher.PublishPendingAsync());

        Assert.Equal([first.ToString(), second.ToString()], app.Queue.Sent.Select(m => m.MessageId));
        var message = app.Queue.Sent.First();
        Assert.Equal(TicketNotification.MessageType, message.Type);
        Assert.Equal("req-a", message.CorrelationId);
        Assert.Equal(1, TicketNotification.FromJson(message.Body)!.TicketId);
        Assert.NotNull((await Row(first)).SentAt);
        Assert.NotNull((await Row(second)).SentAt);
    }

    [Fact]
    public async Task A_sent_row_is_not_sent_again()
    {
        await Reset();
        await AddRow(1);

        Assert.Equal(1, await Publisher.PublishPendingAsync());
        Assert.Equal(0, await Publisher.PublishPendingAsync());
        Assert.Single(app.Queue.Sent);
    }

    [Fact]
    public async Task When_the_queue_is_down_the_row_waits_and_is_sent_once_it_is_back()
    {
        await Reset();
        var id = await AddRow(1);
        app.Queue.FailWith = new HttpRequestException("Service Bus unreachable");

        Assert.Equal(0, await Publisher.PublishPendingAsync());
        var failed = await Row(id);
        Assert.Null(failed.SentAt);
        Assert.Equal(1, failed.Attempts);
        Assert.Contains("Service Bus unreachable", failed.LastError);
        Assert.True(failed.NextAttemptAt > DateTime.UtcNow);

        // The queue is back, but the row waits for its next try time.
        app.Queue.FailWith = null;
        Assert.Equal(0, await Publisher.PublishPendingAsync());

        // Its time has come.
        await WithDb(db => db.OutboxMessages.Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1))));
        Assert.Equal(1, await Publisher.PublishPendingAsync());
        Assert.NotNull((await Row(id)).SentAt);
        Assert.Equal(id.ToString(), Assert.Single(app.Queue.Sent).MessageId);
    }

    [Fact]
    public async Task A_pass_stops_at_the_first_failure_so_the_order_is_kept()
    {
        await Reset();
        var first = await AddRow(1);
        var second = await AddRow(2);
        app.Queue.FailWith = new HttpRequestException("down");

        await Publisher.PublishPendingAsync();

        Assert.Equal(1, (await Row(first)).Attempts);
        Assert.Equal(0, (await Row(second)).Attempts);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(5, 32)]
    [InlineData(20, 300)]
    public void The_wait_between_tries_doubles_up_to_a_maximum(int attempts, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), OutboxPublisher.RetryDelay(attempts, TimeSpan.FromMinutes(5)));
    }
}
