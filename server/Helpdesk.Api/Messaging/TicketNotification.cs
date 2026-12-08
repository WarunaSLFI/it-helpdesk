using System.Text.Json;
using System.Text.Json.Serialization;

namespace Helpdesk.Api.Messaging;

public enum TicketNotificationType { Created, Replied, StatusChanged }

/// <summary>
/// "Something happened to ticket #id". Only ids travel through the queue, never ticket text or emails:
/// the worker reads the current data from the database, the same idea as the SignalR live updates.
/// </summary>
/// <param name="ActorId">Who made the change, so people aren't emailed about their own actions.</param>
/// <param name="CommentId">The new comment, for <see cref="TicketNotificationType.Replied"/>.</param>
public record TicketNotification(int TicketId, TicketNotificationType Type, int ActorId, int? CommentId = null)
{
    public const string MessageType = "TicketNotification";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static TicketNotification? FromJson(string json) => JsonSerializer.Deserialize<TicketNotification>(json, Json);
}
