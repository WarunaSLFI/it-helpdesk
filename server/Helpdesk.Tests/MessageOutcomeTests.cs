using Helpdesk.Api.Messaging.Queue;

namespace Helpdesk.Tests;

/// <summary>The rules every queue follows after the handler ran.</summary>
public class MessageOutcomeTests
{
    private static ReceivedMessage Try(int deliveryCount) => new(new QueueMessage("1", "Test", "{}", null), deliveryCount);

    private static Task<MessageOutcome> Run(Func<Task> handler, int deliveryCount, int max = 5) =>
        MessageOutcome.RunAsync((_, _) => handler(), Try(deliveryCount), max, CancellationToken.None);

    [Fact]
    public async Task Success_completes_the_message()
    {
        Assert.IsType<MessageOutcome.Completed>(await Run(() => Task.CompletedTask, 1));
    }

    [Fact]
    public async Task A_failure_before_the_last_try_is_retried()
    {
        var outcome = Assert.IsType<MessageOutcome.Retry>(await Run(() => throw new IOException("down"), 4));
        Assert.IsType<IOException>(outcome.Error);
    }

    [Fact]
    public async Task A_failure_on_the_last_try_is_dead_lettered_with_the_error()
    {
        var outcome = Assert.IsType<MessageOutcome.DeadLetter>(await Run(() => throw new IOException("down"), 5));
        Assert.Equal("Failed 5 times. Last error: IOException: down", outcome.Reason);
    }

    [Fact]
    public async Task A_permanent_failure_is_dead_lettered_on_the_first_try()
    {
        var outcome = Assert.IsType<MessageOutcome.DeadLetter>(await Run(() => throw new PermanentMessageFailure("Unreadable"), 1));
        Assert.Equal("Unreadable", outcome.Reason);
    }

    [Fact]
    public async Task Stopping_the_app_is_not_a_failure()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MessageOutcome.RunAsync(
            (_, ct) => Task.FromCanceled(ct), Try(1), 5, cts.Token));
    }
}
