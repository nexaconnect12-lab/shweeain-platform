using System.Globalization;
using System.Text.Json;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>
/// Push texts in the device's language (FR-NTF-01 localisation). A push shows on the lock screen and goes through Google,
/// so it carries only what the public sees of an ad (title, price with its basis, station, picture): never the saved
/// search's name (the person's own words) and never who wrote a message. The beginning of a chat message is shown unless
/// its reader turned that off (ADR-0017, amended 2026-12-31).
/// </summary>
public static class PushTemplates
{
    /// <summary>Rooms a digest names; the others are counted.</summary>
    public const int DigestRooms = 3;

    /// <summary>Longest part of a chat message a push shows.</summary>
    public const int MaxMessageLength = 150;

    private const int MaxNameLength = 60;
    private static readonly string[] MonthsMy = ["ဇန်", "ဖေ", "မတ်", "ဧ", "မေ", "ဇွန်", "ဇူ", "ဩ", "စက်", "အောက်", "နို", "ဒီ"];

    /// <param name="listing">The ad it is about, when its reader may be told of it.</param>
    /// <param name="zone">For the day an ad expires.</param>
    /// <param name="message">The chat message, when its reader wants to see it.</param>
    public static (string Title, string Body) For(InboxNotification notification, NotificationLanguage language, PushListing? listing = null, TimeZoneInfo? zone = null, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(notification);
        using var data = JsonDocument.Parse(notification.Data);
        var root = data.RootElement;
        var my = language == NotificationLanguage.My;
        var ad = listing is null ? null : TitleOf(listing.TitleEn, listing.TitleMy, my);
        switch (notification.Kind)
        {
            case NotificationKind.SavedSearchMatch:
                var room = ad ?? TitleOf(Text(root, "titleEn"), Text(root, "titleMy"), my);
                // A folded notification shows about 30 characters of each line: the price with its basis fills the first,
                // the station comes before the title. Titles often name the station already.
                var station = listing?.Station is { } name && room?.Contains(name, StringComparison.OrdinalIgnoreCase) != true
                    ? $"MRT: {name}"
                    : null;
                if (Price(listing?.Price, my) is { } price)
                {
                    return (price, string.Join(" · ", new[] { my ? "အခန်းအသစ်" : "New room", station, room }.OfType<string>()));
                }

                return my
                    ? ("သိမ်းထားသော ရှာဖွေမှုအတွက် အခန်းအသစ်", room ?? "သိမ်းထားသော ရှာဖွေမှုနှင့် ကိုက်ညီသော အခန်းအသစ် ရှိပါသည်။")
                    : ("New room for your saved search", room ?? "A new room fits your saved search.");
            case NotificationKind.WantedMatch:
                return my
                    ? ("သင့်အခန်းကို ရှာနေသူ ရှိပါသည်", ad is null ? "သင့်ကြော်ငြာနှင့် ကိုက်ညီသော အခန်းရှာဖွေမှု အသစ် ရှိပါသည်။" : $"သင့်ကြော်ငြာ - {ad}")
                    : ("Someone is looking for a room like yours", ad is null ? "A new room request fits your listing." : $"Your ad: {ad}");
            case NotificationKind.ExpiryReminder when Text(root, "step") is { } step:
                return (my, step) switch
                {
                    (true, "paused") => ("သင့်ကြော်ငြာကို ခေတ္တရပ်ထားပါသည်", About(ad, " - ", "အခန်းငှားရန် ရှိသေးပါက ပြန်ပြရန် တို့အိမ်ကို ဖွင့်ပါ။")),
                    (false, "paused") => ("Your ad is paused", About(ad, ": ", "Still available? Open TohEain to show it again.")),
                    (true, _) => ("အခန်း ငှားရန် ရှိသေးပါသလား။", About(ad, " - ", "ဖြေရန် တို့အိမ်ကို ဖွင့်ပါ။ မဖြေပါက ကြော်ငြာကို ခေတ္တရပ်ထားပါမည်။")),
                    _ => ("Is the room still available?", About(ad, ": ", "Open TohEain to answer. Without an answer the ad will be paused.")),
                };
            case NotificationKind.ExpiryReminder:
                var day = Text(root, "expiresAt") is { } raw && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expires) && zone is not null
                    ? TimeZoneInfo.ConvertTime(expires, zone)
                    : (DateTimeOffset?)null;
                return my
                    ? (day is { } d ? $"သင့်ကြော်ငြာ {MonthsMy[d.Month - 1]} {d.Day.ToString(CultureInfo.InvariantCulture)} တွင် သက်တမ်းကုန်ပါမည်" : "သင့်ကြော်ငြာ မကြာမီ သက်တမ်းကုန်ပါမည်",
                        About(ad, " - ", "ဆက်လက်ပြသရန် ပြန်တင်ပါ။ ငှားပြီးပါက ငှားပြီးကြောင်း မှတ်ပါ။"))
                    : (day is { } e ? $"Your ad expires on {e.ToString("MMM d", CultureInfo.InvariantCulture)}" : "Your ad expires soon",
                        About(ad, ": ", "Repost it to keep it online, or mark it as rented."));
            case NotificationKind.MessageReceived:
                // Never the sender (ADR-0017).
                var request = Text(root, "subjectKind") == "wanted_request";
                if (!string.IsNullOrWhiteSpace(message))
                {
                    return (request ? (my ? "အခန်းရှာဖွေမှု အကြောင်း" : "About a room request") : ad ?? (my ? "မက်ဆေ့ချ် အသစ်" : "New message"), Beginning(message));
                }

                return my
                    ? ("မက်ဆေ့ချ် အသစ်", request ? "အခန်းရှာဖွေမှု အကြောင်း" : ad is null ? "ဖတ်ရန် တို့အိမ်ကို ဖွင့်ပါ။" : $"ကြော်ငြာ - {ad}")
                    : ("New message", request ? "About a room request" : ad is null ? "Open TohEain to read it." : $"About: {ad}");
            case NotificationKind.ModerationNotice:
                // The reason is shown in the app, in the person's language; the push only says what happened.
                var (title, next) = Moderation(my, Text(root, "decision"));
                return (title, About(ad, my ? " - " : ": ", next));
            default:
                throw new ArgumentOutOfRangeException(nameof(notification));
        }
    }

    private static (string Title, string Next) Moderation(bool my, string? decision) => (my, decision) switch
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

    /// <summary>One push for the day's digest of daily saved searches: the first rooms, a line each, and how many more.</summary>
    public static (string Title, string Body) Digest(int count, IReadOnlyList<PushListing> rooms, NotificationLanguage language)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var n = count.ToString(CultureInfo.InvariantCulture);
        var my = language == NotificationLanguage.My;
        var lines = rooms.Take(DigestRooms).Select(r => string.Join(" · ", new[] { Price(r.Price, my), TitleOf(r.TitleEn, r.TitleMy, my) }.OfType<string>())).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0)
        {
            return my
                ? ("သိမ်းထားသော ရှာဖွေမှုများအတွက် အခန်းအသစ်များ", $"ယနေ့ အခန်းအသစ် {n} ခု ကိုက်ညီပါသည်။")
                : ("New rooms for your saved searches", count == 1 ? "1 new room fits your saved searches today." : $"{n} new rooms fit your saved searches today.");
        }

        if (count > lines.Count)
        {
            var more = (count - lines.Count).ToString(CultureInfo.InvariantCulture);
            lines.Add(my ? $"နောက်ထပ် {more} ခု" : $"and {more} more");
        }

        return (my ? $"အခန်းအသစ် {n} ခု - သိမ်းထားသော ရှာဖွေမှုများ" : count == 1 ? "1 new room for your saved searches" : $"{n} new rooms for your saved searches", string.Join('\n', lines));
    }

    /// <summary>The ad a notification is about, or null.</summary>
    public static Guid? ListingId(InboxNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        using var data = JsonDocument.Parse(notification.Data);
        var key = notification.Kind != NotificationKind.MessageReceived ? "listingId" : Text(data.RootElement, "subjectKind") == "listing" ? "subjectId" : null;
        return key is not null && Guid.TryParse(Text(data.RootElement, key), out var id) ? id : null;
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

    private static string About(string? ad, string separator, string text) => ad is null ? text : ad + separator + text;

    /// <summary>The title in the device's language, or the other one.</summary>
    private static string? TitleOf(string? en, string? my, bool preferMy) =>
        (preferMy ? my ?? en : en ?? my) is { Length: > 0 } title ? Clip(title) : null;

    /// <summary>A price always carries its basis; null when the basis is not known.</summary>
    private static string? Price(PushPrice? price, bool my)
    {
        var basis = (price?.Basis, my) switch
        {
            ("per_person", false) => "per person",
            ("per_person", true) => "တစ်ဦးချင်း",
            ("per_bed", false) => "per bed",
            ("per_bed", true) => "ကုတင်တစ်လုံးလျှင်",
            ("per_room", false) => "whole room",
            ("per_room", true) => "အခန်းတစ်ခန်းလုံး",
            ("per_property", false) => "whole unit",
            ("per_property", true) => "နေရာတစ်ခုလုံး",
            _ => null,
        };
        if (price is null || basis is null)
        {
            return null;
        }

        var amount = (price.Currency == "SGD" ? "S$" : price.Currency + " ") + price.Amount.ToString(decimal.IsInteger(price.Amount) ? "#,0" : "#,0.00", CultureInfo.InvariantCulture);
        return my ? $"တစ်လလျှင် {amount} ({basis})" : $"{amount} / month ({basis})";
    }

    /// <summary>On one line, and never cut inside an emoji or a Myanmar syllable's signs.</summary>
    private static string Beginning(string message)
    {
        var line = string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= MaxMessageLength)
        {
            return line;
        }

        var end = 0;
        while (StringInfo.GetNextTextElementLength(line, end) is var next && end + next < MaxMessageLength)
        {
            end += next;
        }

        return line[..end].TrimEnd() + "…";
    }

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
