namespace Helpdesk.Api.Messaging.Queue;

/// <summary>What should happen to a message after the handler ran. Shared by every queue, so they all follow the same rules.</summary>
public abstract record MessageOutcome
{
    public sealed record Completed : MessageOutcome;

    /// <summary>Failed, but another try may work.</summary>
    public sealed record Retry(Exception Error) : MessageOutcome;

    /// <summary>Give up: move to the dead-letter queue.</summary>
    public sealed record DeadLetter(string Reason) : MessageOutcome;

    /// <summary>
    /// Runs the handler and decides: done, try again, or dead-letter
    /// (on a <see cref="PermanentMessageFailure"/>, or when this was the last allowed try).
    /// </summary>
    public static async Task<MessageOutcome> RunAsync(
        Func<ReceivedMessage, CancellationToken, Task> handler, ReceivedMessage received, int maxDeliveryCount, CancellationToken ct)
    {
        try
        {
            await handler(received, ct);
            return new Completed();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (PermanentMessageFailure ex)
        {
            return new DeadLetter(ex.Message);
        }
        catch (Exception ex)
        {
            return received.DeliveryCount >= maxDeliveryCount
                ? new DeadLetter($"Failed {received.DeliveryCount} times. Last error: {ex.GetType().Name}: {ex.Message}")
                : new Retry(ex);
        }
    }
}
