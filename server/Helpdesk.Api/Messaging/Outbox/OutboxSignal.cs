namespace Helpdesk.Api.Messaging.Outbox;

/// <summary>
/// Wakes the dispatcher right after new outbox rows are committed, so emails go out at once
/// instead of at the next poll. Polling stays as a safety net (e.g. for rows from before a restart).
/// </summary>
public sealed class OutboxSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Wake()
    {
        try { _signal.Release(); }
        catch (SemaphoreFullException) { /* already awake */ }
    }

    /// <summary>Waits until woken or until the timeout. Returns true when woken.</summary>
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _signal.WaitAsync(timeout, ct);
}
