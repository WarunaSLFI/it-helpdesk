namespace Helpdesk.Api.Messaging;

/// <summary>Settings for the outbox and the queue. Section "Messaging" in configuration.</summary>
public class MessagingOptions
{
    public const string Section = "Messaging";

    /// <summary>Run the outbox dispatcher and the email worker. Tests turn this off to drive them by hand.</summary>
    public bool BackgroundServices { get; set; } = true;

    /// <summary>How often the outbox is checked when nothing wakes the dispatcher up.</summary>
    public TimeSpan OutboxPollInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Outbox rows sent per pass.</summary>
    public int OutboxBatchSize { get; set; } = 50;

    /// <summary>Longest wait between tries when the queue can't be reached.</summary>
    public TimeSpan OutboxMaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How many times a message is handled before it goes to the dead-letter queue.</summary>
    public int MaxDeliveryCount { get; set; } = 5;

    /// <summary>Wait before a failed message is tried again (in-memory queue).</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);
}
