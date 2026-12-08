using Helpdesk.Api.Messaging;
using Helpdesk.Api.Messaging.Queue;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Helpdesk.Tests;

/// <summary>The in-memory queue retries failed messages and dead-letters them in the end, like Service Bus.</summary>
public class InMemoryQueueTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private static InMemoryQueue NewQueue(int maxDeliveryCount = 3) => new(
        Options.Create(new MessagingOptions { MaxDeliveryCount = maxDeliveryCount, RetryDelay = TimeSpan.FromMilliseconds(10) }),
        NullLogger<InMemoryQueue>.Instance);

    private static QueueMessage Message(string id = "1") => new(id, "Test", "{}", "req-1");

    /// <summary>Runs the consumer until <paramref name="done"/> is true (or the wait runs out).</summary>
    private static async Task Consume(InMemoryQueue queue, Func<ReceivedMessage, Task> handler, Func<bool> done)
    {
        using var cts = new CancellationTokenSource(Wait);
        var consuming = queue.ConsumeAsync((m, _) => handler(m), cts.Token);
        while (!done() && !cts.IsCancellationRequested) await Task.Delay(10);
        await cts.CancelAsync();
        try { await consuming; } catch (OperationCanceledException) { }
    }

    [Fact]
    public async Task A_message_is_delivered_once_when_the_handler_succeeds()
    {
        var queue = NewQueue();
        await queue.SendAsync(Message());

        var seen = new List<ReceivedMessage>();
        await Consume(queue, m => { seen.Add(m); return Task.CompletedTask; }, () => seen.Count == 1);
        await Task.Delay(50); // nothing else should arrive

        var received = Assert.Single(seen);
        Assert.Equal(1, received.DeliveryCount);
        Assert.Equal("req-1", received.Message.CorrelationId);
        Assert.Empty(queue.DeadLetters);
    }

    [Fact]
    public async Task A_failed_message_is_retried_until_it_succeeds()
    {
        var queue = NewQueue(maxDeliveryCount: 3);
        await queue.SendAsync(Message());

        var tries = new List<int>();
        await Consume(queue, m =>
        {
            tries.Add(m.DeliveryCount);
            return m.DeliveryCount < 3 ? throw new IOException("mail server down") : Task.CompletedTask;
        }, () => tries.Count == 3);

        Assert.Equal([1, 2, 3], tries);
        Assert.Empty(queue.DeadLetters);
    }

    [Fact]
    public async Task A_message_that_keeps_failing_goes_to_the_dead_letter_queue()
    {
        var queue = NewQueue(maxDeliveryCount: 3);
        await queue.SendAsync(Message("42"));

        var tries = 0;
        await Consume(queue, _ => { tries++; throw new IOException("mail server down"); }, () => !queue.DeadLetters.IsEmpty);

        Assert.Equal(3, tries);
        var (message, reason) = Assert.Single(queue.DeadLetters);
        Assert.Equal("42", message.MessageId);
        Assert.Contains("mail server down", reason);
    }

    [Fact]
    public async Task A_permanent_failure_is_dead_lettered_without_retrying()
    {
        var queue = NewQueue(maxDeliveryCount: 5);
        await queue.SendAsync(Message());

        var tries = 0;
        await Consume(queue, _ => { tries++; throw new PermanentMessageFailure("Unreadable body"); }, () => !queue.DeadLetters.IsEmpty);

        Assert.Equal(1, tries);
        Assert.Equal("Unreadable body", Assert.Single(queue.DeadLetters).Reason);
    }

    [Fact]
    public async Task One_bad_message_does_not_block_the_next_one()
    {
        var queue = NewQueue(maxDeliveryCount: 2);
        await queue.SendAsync(Message("bad"));
        await queue.SendAsync(Message("good"));

        var handled = new List<string>();
        await Consume(queue, m =>
        {
            if (m.Message.MessageId == "bad") throw new IOException("boom");
            handled.Add(m.Message.MessageId);
            return Task.CompletedTask;
        }, () => handled.Count == 1 && !queue.DeadLetters.IsEmpty);

        Assert.Equal(["good"], handled);
        Assert.Equal("bad", Assert.Single(queue.DeadLetters).Message.MessageId);
    }
}
