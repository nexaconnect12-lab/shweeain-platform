using System.Text.Json;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>A message that is not a valid alert or reminder event; it goes to the dead-letter queue.</summary>
public sealed class InvalidNotificationEventException : Exception
{
    public InvalidNotificationEventException()
    {
    }

    public InvalidNotificationEventException(string message)
        : base(message)
    {
    }

    public InvalidNotificationEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Turns <c>alert.matched</c> v1 (Search's matcher), <c>listing.expiry_reminder_due</c> and <c>listing.availability_check_due</c> v1 (Listing) and
/// <c>messaging.message_received</c> v1 (Messaging, ADR-0017) into notifications (ADR-0016). Only known fields are kept, with their lengths checked, so the inbox never stores what a producer added.
/// </summary>
public static class NotificationEvents
{
    public const string AlertMatched = "alert.matched";
    public const string ExpiryReminderDue = "listing.expiry_reminder_due";
    public const string AvailabilityCheckDue = "listing.availability_check_due";
    public const string MessageReceived = "messaging.message_received";

    public static readonly IReadOnlySet<string> Types = new HashSet<string>(StringComparer.Ordinal) { AlertMatched, ExpiryReminderDue, AvailabilityCheckDue, MessageReceived };

    private const int MaxTextLength = 200;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Null for an event type or version this consumer does not handle (acknowledged and ignored).</summary>
    /// <exception cref="InvalidNotificationEventException">The message is malformed.</exception>
    public static IncomingNotification? Parse(ReadOnlyMemory<byte> body)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(body);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            throw new InvalidNotificationEventException("Not JSON.", ex);
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidNotificationEventException("Not an event envelope.");
        }

        var type = String(root, "eventType", required: true)!;
        if (!Types.Contains(type) || !root.TryGetProperty("eventVersion", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v != 1)
        {
            return null;
        }

        var eventId = Id(root, "eventId");
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidNotificationEventException("Missing data.");
        }

        if (type == MessageReceived)
        {
            var subjectKind = String(data, "subjectKind", required: true);
            if (subjectKind is not ("listing" or "wanted_request"))
            {
                throw new InvalidNotificationEventException("Unknown subject kind.");
            }

            return new IncomingNotification(eventId, Id(data, "recipientId"), NotificationKind.MessageReceived, JsonSerializer.Serialize(new
            {
                ConversationId = Id(data, "conversationId"),
                SubjectKind = subjectKind,
                SubjectId = Id(data, "subjectId"),
            }, Json), Daily: false);
        }

        if (type == ExpiryReminderDue)
        {
            var listingId = Id(data, "listingId");
            var advertiserId = Id(data, "advertiserId");
            var expiresAt = Date(data, "expiresAt");
            return new IncomingNotification(eventId, advertiserId, NotificationKind.ExpiryReminder,
                JsonSerializer.Serialize(new { ListingId = listingId, ExpiresAt = expiresAt }, Json), Daily: false);
        }

        if (type == AvailabilityCheckDue)
        {
            var step = String(data, "step", required: true);
            if (step is not ("ask" or "paused"))
            {
                throw new InvalidNotificationEventException("Unknown step.");
            }

            // Of the expiry reminder's kind: the same setting turns both off, and apps that do not know the step show the
            // reminder and open the ad, where the question can be answered.
            return new IncomingNotification(eventId, Id(data, "advertiserId"), NotificationKind.ExpiryReminder,
                JsonSerializer.Serialize(new { ListingId = Id(data, "listingId"), Step = step }, Json), Daily: false);
        }

        var kind = String(data, "kind", required: true);
        var userId = Id(data, "userId");
        var frequency = String(data, "frequency", required: true);
        if (frequency is not ("instant" or "daily"))
        {
            throw new InvalidNotificationEventException("Unknown frequency.");
        }

        return kind switch
        {
            "saved_search" => new IncomingNotification(eventId, userId, NotificationKind.SavedSearchMatch, JsonSerializer.Serialize(new
            {
                SavedSearchId = Id(data, "savedSearchId"),
                SavedSearchName = String(data, "savedSearchName", required: true),
                ListingId = Id(data, "listingId"),
                TitleEn = String(data, "titleEn", required: false),
                TitleMy = String(data, "titleMy", required: false),
            }, Json), frequency == "daily"),
            "wanted_request" => new IncomingNotification(eventId, userId, NotificationKind.WantedMatch, JsonSerializer.Serialize(new
            {
                RequestId = Id(data, "requestId"),
                ListingId = Id(data, "listingId"),
            }, Json), Daily: false),
            _ => throw new InvalidNotificationEventException("Unknown alert kind."),
        };
    }

    private static Guid Id(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty
            ? id
            : throw new InvalidNotificationEventException("Invalid " + name + ".");

    private static DateTimeOffset Date(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date)
            ? date
            : throw new InvalidNotificationEventException("Invalid " + name + ".");

    private static string? String(JsonElement element, string name, bool required)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return required ? throw new InvalidNotificationEventException("Missing " + name + ".") : null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidNotificationEventException("Invalid " + name + ".");
        }

        var text = value.GetString()!;
        return text.Length is 0 or > MaxTextLength || text.Any(char.IsControl)
            ? throw new InvalidNotificationEventException("Invalid " + name + ".")
            : text;
    }
}
