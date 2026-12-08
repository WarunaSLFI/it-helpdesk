using Helpdesk.Api.Data;
using Helpdesk.Api.Messaging.Queue;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Helpdesk.Api.Messaging.Outbox;

/// <summary>
/// Moves waiting outbox rows to the queue and marks them as sent.
/// Rows are locked with FOR UPDATE SKIP LOCKED, so two copies of the app never send the same row at the same time.
/// If the app stops after sending but before saving "sent", the row is sent again on the next pass:
/// delivery is "at least once", so in rare cases an email can arrive twice. No email is ever lost.
/// </summary>
public class OutboxPublisher(
    IServiceScopeFactory scopes, IMessageQueue queue, IOptions<MessagingOptions> options, ILogger<OutboxPublisher> logger)
{
    /// <summary>One pass. Returns how many rows were put on the queue.</summary>
    public async Task<int> PublishPendingAsync(CancellationToken ct = default)
    {
        var settings = options.Value;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HelpdeskDb>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var now = DateTime.UtcNow;
        var batch = await db.OutboxMessages
            .FromSql($"""
                SELECT * FROM helpdesk."OutboxMessages"
                WHERE "SentAt" IS NULL AND "NextAttemptAt" <= {now}
                ORDER BY "Id"
                LIMIT {settings.OutboxBatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var row in batch)
        {
            using var _ = logger.BeginScope(new Dictionary<string, object?> { ["RequestId"] = row.RequestId, ["OutboxId"] = row.Id });
            try
            {
                await queue.SendAsync(new QueueMessage(row.Id.ToString(), row.Type, row.Payload, row.RequestId), ct);
                row.SentAt = DateTime.UtcNow;
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                row.Attempts++;
                row.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}", 2000);
                row.NextAttemptAt = DateTime.UtcNow + RetryDelay(row.Attempts, settings.OutboxMaxRetryDelay);
                logger.LogWarning(ex, "Could not put outbox message {OutboxId} on the queue (try {Attempts}), next try at {NextAttemptAt:O}",
                    row.Id, row.Attempts, row.NextAttemptAt);
                // The queue is probably down: stop this pass, keep the order, and try again later.
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (sent > 0) logger.LogDebug("Put {Count} outbox message(s) on the queue", sent);
        return sent;
    }

    /// <summary>2, 4, 8, 16 … seconds, up to the maximum.</summary>
    public static TimeSpan RetryDelay(int attempts, TimeSpan max) =>
        TimeSpan.FromSeconds(Math.Min(Math.Pow(2, Math.Min(attempts, 30)), max.TotalSeconds));

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}
