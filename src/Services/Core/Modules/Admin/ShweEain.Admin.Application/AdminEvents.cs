using System.Text.Json;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>A message that is not a valid report event; it goes to the dead-letter queue.</summary>
public sealed class InvalidAdminEventException : Exception
{
    public InvalidAdminEventException()
    {
    }

    public InvalidAdminEventException(string message)
        : base(message)
    {
    }

    public InvalidAdminEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Reads <c>messaging.report_filed</c> v1 (ADR-0018). Only the known fields are taken, with their types checked; the
/// event never carries the evidence, which stays in Messaging.
/// </summary>
public static class AdminEvents
{
    public const string ReportFiled = "messaging.report_filed";

    /// <summary>Null for an event type or version this consumer does not handle (acknowledged and ignored).</summary>
    /// <exception cref="InvalidAdminEventException">The message is malformed.</exception>
    public static MessageReportFiled? Parse(ReadOnlyMemory<byte> body)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(body);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidAdminEventException("Not JSON.", ex);
        }

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("eventType", out var type) || type.ValueKind != JsonValueKind.String)
        {
            throw new InvalidAdminEventException("Not an event envelope.");
        }

        if (type.GetString() != ReportFiled || !root.TryGetProperty("eventVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != 1)
        {
            return null;
        }

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidAdminEventException("Missing data.");
        }

        var reason = data.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String ? AdminCodes.Parse<ReportReason>(r.GetString()) : null;
        if (reason is not { } parsed || !UserReport.ConversationReasons.Contains(parsed))
        {
            throw new InvalidAdminEventException("Unknown reason.");
        }

        var reporter = Id(data, "reporterId");
        var reported = Id(data, "reportedUserId");
        if (reporter == reported)
        {
            throw new InvalidAdminEventException("A person cannot report themselves.");
        }

        return new MessageReportFiled(Id(root, "eventId"), Id(data, "reportId"), Id(data, "conversationId"), reporter, reported, parsed, Date(data, "createdAt")) { About = About(data) };
    }

    private static (ReportSubjectKind Kind, Guid Id)? About(JsonElement data)
    {
        if (!data.TryGetProperty("subjectKind", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var kind = value.ValueKind == JsonValueKind.String ? AdminCodes.Parse<ReportSubjectKind>(value.GetString()) : null;
        return kind is ReportSubjectKind.Listing or ReportSubjectKind.WantedRequest
            ? (kind.Value, Id(data, "subjectId"))
            : throw new InvalidAdminEventException("Unknown subject kind.");
    }

    private static Guid Id(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id) && id != Guid.Empty
            ? id
            : throw new InvalidAdminEventException($"Missing or invalid {name}.");

    private static DateTimeOffset Date(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date)
            ? date
            : throw new InvalidAdminEventException($"Missing or invalid {name}.");
}
