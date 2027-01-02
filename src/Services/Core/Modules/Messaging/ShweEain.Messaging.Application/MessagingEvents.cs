using System.Text.Json;
using ShweEain.Messaging.Domain;

namespace ShweEain.Messaging.Application;

/// <summary>
/// Integration events of the Messaging module (exchange <c>messaging.events</c>, ADR-0017).
/// <c>messaging.message_received</c> v1: a recipient has a new unread message. It never carries the text or the sender;
/// the Notification module turns it into a generic push. <c>messaging.report_filed</c> v1 (Phase 20, ADR-0018): a
/// conversation was reported; the Admin module opens a case. It carries IDs and the reason only, never the evidence.
/// </summary>
public static class MessagingEvents
{
    public const string MessageReceivedType = "messaging.message_received";
    public const string ReportFiledType = "messaging.report_filed";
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

    internal static MessagingOutboxMessage ReportFiled(ConversationReport report)
    {
        var eventId = Guid.CreateVersion7(report.CreatedAt);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = eventId,
            EventType = ReportFiledType,
            EventVersion = 1,
            OccurredAt = report.CreatedAt,
            AggregateId = report.Id,
            AggregateVersion = 1,
            CorrelationId = (string?)null,
            Priority = NormalPriority,
            Data = new
            {
                ReportId = report.Id,
                report.ConversationId,
                report.ReporterId,
                report.ReportedUserId,
                SubjectKind = report.SubjectKind is SubjectKind.WantedRequest ? "wanted_request" : "listing",
                report.SubjectId,
                Reason = ReasonText(report.Reason),
                report.CreatedAt,
            },
        }, Json);
        return new MessagingOutboxMessage(eventId, ReportFiledType, 1, report.Id, 1, NormalPriority, payload, report.CreatedAt);
    }

    internal static string ReasonText(ReportReason reason) => reason switch
    {
        ReportReason.Spam => "spam",
        ReportReason.Scam => "scam",
        ReportReason.Harassment => "harassment",
        ReportReason.Danger => "danger",
        _ => "other",
    };
}
