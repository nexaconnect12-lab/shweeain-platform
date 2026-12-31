namespace ShweEain.Notification.Domain;

/// <summary>What a notification is about. Stored and sent as snake_case text.</summary>
public enum NotificationKind
{
    /// <summary>A new listing fits one of the person's saved searches.</summary>
    SavedSearchMatch,

    /// <summary>A new Room Wanted request fits one of the advertiser's live listings.</summary>
    WantedMatch,

    /// <summary>One of the advertiser's listings expires soon (Phase 14 reminder).</summary>
    ExpiryReminder,

    /// <summary>
    /// A new chat message (Phase 17, ADR-0017). Push only: it is not an inbox item (the conversation list shows it),
    /// it is recorded as read, and it does not count towards the daily push limit.
    /// </summary>
    MessageReceived,

    /// <summary>
    /// A moderator rejected or removed one of the person's ads, with the reason (Phase 20, ADR-0018). A service notice:
    /// always pushed when push is on, shown in the inbox, and outside the daily push limit.
    /// </summary>
    ModerationNotice,
}

/// <summary>Where a notification's push stands. The inbox records every notification whatever this says.</summary>
public enum PushStatus
{
    /// <summary>Waits for its time (now, or the end of quiet hours).</summary>
    Pending,

    /// <summary>Part of the next daily digest.</summary>
    Digest,

    Sent,

    /// <summary>Push is switched off for the service (<c>Push:Enabled</c> false).</summary>
    Off,

    /// <summary>The person switched off push, or push for this kind.</summary>
    Muted,

    /// <summary>The day's push limit was reached.</summary>
    Capped,

    /// <summary>The person has no registered device.</summary>
    NoDevice,

    /// <summary>The push service refused or could not be reached; not retried.</summary>
    Failed,
}

public enum DevicePlatform
{
    Android,
    Ios,
}

public enum NotificationLanguage
{
    My,
    En,
}

/// <summary>One item of a person's inbox. <c>Data</c> is structured JSON (IDs and names), rendered by the app.</summary>
public sealed class InboxNotification
{
    private InboxNotification()
    {
        Data = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public NotificationKind Kind { get; private set; }

    /// <summary>The ID of the event that caused it; unique, so a redelivered event adds nothing.</summary>
    public Guid SourceEventId { get; private set; }

    public string Data { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public PushStatus PushStatus { get; private set; }

    public DateTimeOffset PushDueAt { get; private set; }

    public DateTimeOffset? PushedAt { get; private set; }

    /// <summary>When a dispatcher took the push to send it (outside any transaction); null while it waits.</summary>
    public DateTimeOffset? PushClaimedAt { get; private set; }

    /// <summary>The push that delivered it: one per instant push, shared by the rows of one digest (the daily cap counts these).</summary>
    public Guid? PushId { get; private set; }

    public static InboxNotification Create(Guid id, Guid userId, NotificationKind kind, Guid sourceEventId, string data, bool digest, DateTimeOffset now, DateTimeOffset pushDueAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(data);
        return new InboxNotification
        {
            Id = id,
            UserId = userId,
            Kind = kind,
            SourceEventId = sourceEventId,
            Data = data,
            CreatedAt = now,
            PushStatus = digest ? PushStatus.Digest : PushStatus.Pending,
            PushDueAt = pushDueAt,
            ReadAt = IsInboxKind(kind) ? null : now,
        };
    }

    /// <summary>Whether items of this kind are shown in the inbox and counted as unread (chat messages are not).</summary>
    public static bool IsInboxKind(NotificationKind kind) => kind != NotificationKind.MessageReceived;

    /// <summary>Whether a sent push of this kind counts towards the daily limit (chat messages and moderation notices do not).</summary>
    public static bool CountsTowardsCap(NotificationKind kind) => kind is not (NotificationKind.MessageReceived or NotificationKind.ModerationNotice);

    /// <summary>Idempotent.</summary>
    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    public bool AwaitsPush => PushStatus is PushStatus.Pending or PushStatus.Digest;

    public void PostponePush(DateTimeOffset until)
    {
        if (AwaitsPush && until > PushDueAt)
        {
            PushDueAt = until;
        }

        PushClaimedAt = null;
    }

    public void SettlePush(PushStatus status, DateTimeOffset now, Guid? pushId = null)
    {
        if (!AwaitsPush || status is PushStatus.Pending or PushStatus.Digest)
        {
            return;
        }

        if (status == PushStatus.Sent && pushId is null)
        {
            throw new ArgumentNullException(nameof(pushId), "A sent push needs its push ID.");
        }

        PushStatus = status;
        PushClaimedAt = null;
        if (status == PushStatus.Sent)
        {
            PushedAt = now;
            PushId = pushId;
        }
    }
}

/// <summary>A person's push choices. Everything is on until changed; the inbox records regardless.</summary>
public sealed class NotificationPreference
{
    private NotificationPreference()
    {
    }

    public Guid UserId { get; private set; }

    public bool PushEnabled { get; private set; } = true;

    public bool SavedSearchAlerts { get; private set; } = true;

    public bool WantedAlerts { get; private set; } = true;

    public bool ExpiryReminders { get; private set; } = true;

    /// <summary>Pushes for new chat messages (Phase 17).</summary>
    public bool Messages { get; private set; } = true;

    /// <summary>Those pushes show the beginning of the message; off, they only say that there is one.</summary>
    public bool MessageText { get; private set; } = true;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static NotificationPreference Default(Guid userId) => new() { UserId = userId };

    public void Change(bool? pushEnabled, bool? savedSearchAlerts, bool? wantedAlerts, bool? expiryReminders, bool? messages, bool? messageText, DateTimeOffset now)
    {
        Messages = messages ?? Messages;
        MessageText = messageText ?? MessageText;
        PushEnabled = pushEnabled ?? PushEnabled;
        SavedSearchAlerts = savedSearchAlerts ?? SavedSearchAlerts;
        WantedAlerts = wantedAlerts ?? WantedAlerts;
        ExpiryReminders = expiryReminders ?? ExpiryReminders;
        UpdatedAt = now;
    }

    public bool AllowsPush(NotificationKind kind) => PushEnabled && kind switch
    {
        NotificationKind.SavedSearchMatch => SavedSearchAlerts,
        NotificationKind.WantedMatch => WantedAlerts,
        NotificationKind.ExpiryReminder => ExpiryReminders,
        NotificationKind.MessageReceived => Messages,
        NotificationKind.ModerationNotice => true,
        _ => false,
    };
}

/// <summary>An app install that receives pushes: its push registration token, platform and language.</summary>
public sealed class PushDevice
{
    private PushDevice()
    {
        Token = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public string Token { get; private set; }

    public DevicePlatform Platform { get; private set; }

    public NotificationLanguage Language { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    public static PushDevice Register(Guid id, Guid userId, string token, DevicePlatform platform, NotificationLanguage language, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        return new PushDevice { Id = id, UserId = userId, Token = token, Platform = platform, Language = language, CreatedAt = now, LastSeenAt = now };
    }

    /// <summary>The same token registered again, possibly by another account after a sign-in on the same phone.</summary>
    public void Refresh(Guid userId, DevicePlatform platform, NotificationLanguage language, DateTimeOffset now)
    {
        UserId = userId;
        Platform = platform;
        Language = language;
        LastSeenAt = now;
    }
}

/// <summary>
/// When pushes may go out (ADR-0016): not in quiet hours, at most a number per local day, and daily saved searches as one
/// digest at a fixed local hour. Times are in the configured time zone; results are in UTC.
/// </summary>
public sealed class PushSchedule
{
    private readonly TimeZoneInfo _zone;
    private readonly TimeOnly _quietStart;
    private readonly TimeOnly _quietEnd;
    private readonly TimeOnly _digestAt;

    public PushSchedule(TimeZoneInfo zone, TimeOnly quietStart, TimeOnly quietEnd, TimeOnly digestAt)
    {
        ArgumentNullException.ThrowIfNull(zone);
        (_zone, _quietStart, _quietEnd, _digestAt) = (zone, quietStart, quietEnd, digestAt);
    }

    /// <summary>Quiet hours wrap midnight when the start is after the end (22:00–08:00); equal times mean none.</summary>
    public bool IsQuiet(DateTimeOffset now)
    {
        if (_quietStart == _quietEnd)
        {
            return false;
        }

        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, _zone).DateTime);
        return _quietStart < _quietEnd
            ? local >= _quietStart && local < _quietEnd
            : local >= _quietStart || local < _quietEnd;
    }

    /// <summary>The end of the current quiet period (only meaningful while <see cref="IsQuiet"/>).</summary>
    public DateTimeOffset QuietEnds(DateTimeOffset now) => Next(TimeZoneInfo.ConvertTime(now, _zone), _quietEnd);

    /// <summary>The next digest time strictly after <paramref name="now"/>.</summary>
    public DateTimeOffset NextDigest(DateTimeOffset now) => Next(TimeZoneInfo.ConvertTime(now, _zone), _digestAt);

    /// <summary>The start of the local day containing <paramref name="now"/>, for the daily cap.</summary>
    public DateTimeOffset StartOfDay(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, _zone);
        var midnight = local.Date;
        return new DateTimeOffset(midnight, _zone.GetUtcOffset(midnight)).ToUniversalTime();
    }

    private DateTimeOffset Next(DateTimeOffset local, TimeOnly at)
    {
        var day = local.Date;
        var candidate = day.Add(at.ToTimeSpan());
        if (candidate <= local.DateTime)
        {
            candidate = candidate.AddDays(1);
        }

        return new DateTimeOffset(candidate, _zone.GetUtcOffset(candidate)).ToUniversalTime();
    }
}
