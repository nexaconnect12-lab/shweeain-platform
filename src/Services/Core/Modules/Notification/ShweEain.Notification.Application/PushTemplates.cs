using System.Globalization;
using System.Text.Json;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>
/// Push texts in the device's language (FR-NTF-01 localisation). Myanmar texts wait for the native-speaker review with
/// the app strings (D-20). A push shows on the lock screen, so it carries only a public listing title, never the
/// saved search's name (the person's own words).
/// </summary>
public static class PushTemplates
{
    private const int MaxNameLength = 60;

    public static (string Title, string Body) For(InboxNotification notification, NotificationLanguage language)
    {
        ArgumentNullException.ThrowIfNull(notification);
        using var data = JsonDocument.Parse(notification.Data);
        var root = data.RootElement;
        var my = language == NotificationLanguage.My;
        switch (notification.Kind)
        {
            case NotificationKind.SavedSearchMatch:
                // The saved search's name stays in the app: it is the person's own words and may be private, and a push
                // shows on the lock screen. The listing title is public.
                var title = Clip((my ? Text(root, "titleMy") ?? Text(root, "titleEn") : Text(root, "titleEn") ?? Text(root, "titleMy")) ?? string.Empty);
                return my
                    ? ("သိမ်းထားသော ရှာဖွေမှုအတွက် အခန်းအသစ်", title.Length > 0 ? title : "သိမ်းထားသော ရှာဖွေမှုနှင့် ကိုက်ညီသော အခန်းအသစ် ရှိပါသည်။")
                    : ("New room for your saved search", title.Length > 0 ? title : "A new room fits your saved search.");
            case NotificationKind.WantedMatch:
                return my
                    ? ("သင့်အခန်းကို ရှာနေသူ ရှိပါသည်", "သင့်ကြော်ငြာနှင့် ကိုက်ညီသော အခန်းရှာဖွေမှု အသစ် ရှိပါသည်။")
                    : ("Someone is looking for a room like yours", "A new room request fits your listing.");
            case NotificationKind.ExpiryReminder:
                return my
                    ? ("သင့်ကြော်ငြာ မကြာမီ သက်တမ်းကုန်ပါမည်", "ဆက်လက်ပြသရန် ပြန်တင်ပါ သို့မဟုတ် ရရှိနိုင်ကြောင်း အတည်ပြုပါ။")
                    : ("Your ad expires soon", "Repost it or confirm it is still available to keep it live.");
            case NotificationKind.MessageReceived:
                // Never the sender or the text: a push shows on the lock screen (ADR-0017).
                return my
                    ? ("မက်ဆေ့ချ် အသစ်", "ဖတ်ရန် တို့အိမ်ကို ဖွင့်ပါ။")
                    : ("New message", "Open TohEain to read it.");
            case NotificationKind.ModerationNotice:
                // The reason is shown in the app, in the person's language; the push only says what happened.
                return (my, Text(root, "decision")) switch
                {
                    (true, "restored") => ("သင့်ကြော်ငြာကို ပြန်ဖွင့်ပေးထားပါသည်", "ပြန်လည်ပြသရန် တို့အိမ်ကို ဖွင့်ပါ။"),
                    (false, "restored") => ("Your ad was given back", "Open TohEain to show it again."),
                    (true, "appeal_declined") => ("သင့်ကြော်ငြာကို ပြန်စစ်ဆေးပြီးပါပြီ", "ရလဒ်ကို တို့အိမ်တွင် ကြည့်ပါ။"),
                    (false, "appeal_declined") => ("Your ad was reviewed again", "Open TohEain to see the result."),
                    (true, "photo_removed") => ("သင့်ကြော်ငြာမှ ဓာတ်ပုံတစ်ပုံကို ဖယ်ရှားလိုက်ပါသည်", "အကြောင်းရင်းကို တို့အိမ်တွင် ကြည့်ပါ။"),
                    (false, "photo_removed") => ("A photo was removed from your ad", "Open TohEain to see why."),
                    (true, "removed") => ("သင့်ကြော်ငြာကို ဖယ်ရှားလိုက်ပါသည်", "အကြောင်းရင်းကို တို့အိမ်တွင် ကြည့်ပါ။"),
                    (true, _) => ("သင့်ကြော်ငြာကို အတည်မပြုပါ", "အကြောင်းရင်းနှင့် ပြင်ဆင်နည်းကို တို့အိမ်တွင် ကြည့်ပါ။"),
                    (false, "removed") => ("Your ad was removed", "Open TohEain to see why."),
                    _ => ("Your ad was not approved", "Open TohEain to see why and how to fix it."),
                };
            default:
                throw new ArgumentOutOfRangeException(nameof(notification));
        }
    }

    /// <summary>One push for the day's digest of daily saved searches.</summary>
    public static (string Title, string Body) Digest(int count, NotificationLanguage language)
    {
        var n = count.ToString(CultureInfo.InvariantCulture);
        return language == NotificationLanguage.My
            ? ("သိမ်းထားသော ရှာဖွေမှုများအတွက် အခန်းအသစ်များ", $"ယနေ့ အခန်းအသစ် {n} ခု ကိုက်ညီပါသည်။")
            : ("New rooms for your saved searches", count == 1 ? "1 new room fits your saved searches today." : $"{n} new rooms fit your saved searches today.");
    }

    /// <summary>What the app needs to open the right screen: the kind and IDs, never personal text.</summary>
    public static IReadOnlyDictionary<string, string> Data(InboxNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var result = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["kind"] = NotificationTexts.Of(notification.Kind),
            ["notificationId"] = notification.Id.ToString(),
        };
        using var data = JsonDocument.Parse(notification.Data);
        foreach (var key in new[] { "listingId", "requestId", "savedSearchId", "conversationId" })
        {
            if (Text(data.RootElement, key) is { } value)
            {
                result[key] = value;
            }
        }

        return result;
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Clip(string text) => text.Length <= MaxNameLength ? text : text[..(MaxNameLength - 1)] + "…";
}

/// <summary>snake_case wire text of the notification enums.</summary>
public static class NotificationTexts
{
    public static string Of(NotificationKind kind) => kind switch
    {
        NotificationKind.SavedSearchMatch => "saved_search_match",
        NotificationKind.WantedMatch => "wanted_match",
        NotificationKind.ExpiryReminder => "expiry_reminder",
        NotificationKind.MessageReceived => "message_received",
        NotificationKind.ModerationNotice => "moderation_notice",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
