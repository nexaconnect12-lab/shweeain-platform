using System.Text.Json;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Application;

/// <summary>
/// Integration events of the Messaging module (exchange <c>messaging.events</c>, ADR-0017). Only
/// <c>messaging.message_received</c> v1: a recipient has a new unread message. It never carries the text or the sender;
/// the Notification module turns it into a generic push.
/// </summary>
public static class MessagingEvents
{
    public const string MessageReceivedType = "messaging.message_received";
    public const string NormalPriority = "normal";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static MessagingOutboxMessage MessageReceived(Conversation conversation, Guid recipientId, DateTimeOffset occurredAt)
    {
        var eventId = Guid.CreateVersion7(occurredAt);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = eventId,
            EventType = MessageReceivedType,
            EventVersion = 1,
            OccurredAt = occurredAt,
            AggregateId = conversation.Id,
            AggregateVersion = conversation.LastSeq,
            CorrelationId = (string?)null,
            Priority = NormalPriority,
            Data = new
            {
                ConversationId = conversation.Id,
                RecipientId = recipientId,
                SubjectKind = conversation.SubjectKind == SubjectKind.Listing ? "listing" : "wanted_request",
                conversation.SubjectId,
            },
        }, Json);
        return new MessagingOutboxMessage(eventId, MessageReceivedType, 1, conversation.Id, conversation.LastSeq, NormalPriority, payload, occurredAt);
    }
}
