using System.ComponentModel.DataAnnotations;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>Inbox, devices and push timing (section <c>Notifications</c>, ADR-0016).</summary>
public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>Inbox items older than this are deleted.</summary>
    [Range(1, 3650)] public int RetentionDays { get; set; } = 90;

    [Range(1, 100)] public int MaxDevicesPerUser { get; set; } = 10;

    [Range(1, 1000)] public int MaxPushesPerDay { get; set; } = 10;

    /// <summary>Local time (HH:mm) quiet hours start; pushes wait until <see cref="QuietHoursEnd"/>. Equal times: none.</summary>
    [Required, RegularExpression("^([01][0-9]|2[0-3]):[0-5][0-9]$")] public string QuietHoursStart { get; set; } = "22:00";

    [Required, RegularExpression("^([01][0-9]|2[0-3]):[0-5][0-9]$")] public string QuietHoursEnd { get; set; } = "08:00";

    /// <summary>Local time (HH:mm) of the daily digest of saved searches set to "daily".</summary>
    [Required, RegularExpression("^([01][0-9]|2[0-3]):[0-5][0-9]$")] public string DigestTime { get; set; } = "19:00";

    [Required] public string TimeZone { get; set; } = "Asia/Singapore";

    [Range(5, 100)] public int InboxPageSize { get; set; } = 30;

    [Range(64, 1024)] public int MaxTokenLength { get; set; } = 512;

    /// <summary>Consumes <c>alert.matched</c> and <c>listing.expiry_reminder_due</c> from RabbitMQ.</summary>
    public bool ConsumerEnabled { get; set; } = true;

    [Required, RegularExpression("^[a-z][a-z0-9_.-]{2,100}$")] public string Queue { get; set; } = "notification.dispatch";

    [Range(0, 20)] public int MaxDeliveryAttempts { get; set; } = 5;

    [Range(1, 600)] public int RetryDelaySeconds { get; set; } = 10;

    [Range(4096, 1024 * 1024)] public int MaxMessageBytes { get; set; } = 64 * 1024;

    /// <summary>Sends due pushes and deletes old inbox items.</summary>
    public bool DispatcherEnabled { get; set; } = true;

    [Range(1, 3600)] public int DispatchIntervalSeconds { get; set; } = 5;

    [Range(1, 1000)] public int DispatchBatchSize { get; set; } = 100;

    /// <summary>A claimed push not settled within this time is marked failed (the dispatcher stopped while sending).</summary>
    [Range(60, 86_400)] public int PushClaimLeaseSeconds { get; set; } = 1800;

    [Range(1, 10_000)] public int ReadsPerMinute { get; set; } = 120;

    [Range(1, 10_000)] public int WritesPerMinute { get; set; } = 30;

    public PushSchedule Schedule() => new(
        TimeZoneInfo.FindSystemTimeZoneById(TimeZone), TimeOnly.ParseExact(QuietHoursStart, "HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        TimeOnly.ParseExact(QuietHoursEnd, "HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        TimeOnly.ParseExact(DigestTime, "HH:mm", System.Globalization.CultureInfo.InvariantCulture));
}

/// <summary>An incoming event turned into a notification (<see cref="NotificationEvents"/>).</summary>
public sealed record IncomingNotification(Guid SourceEventId, Guid UserId, NotificationKind Kind, string Data, bool Daily);

public sealed record InboxPage(IReadOnlyList<InboxNotification> Items, string? NextCursor, int UnreadCount);

/// <summary>A push to one device. <paramref name="Picture"/> is a public https address the phone loads by itself.</summary>
public sealed record PushMessage(string Token, DevicePlatform Platform, string Title, string Body, IReadOnlyDictionary<string, string> Data, string? Picture = null);

/// <summary>A monthly price; <paramref name="Basis"/> is the wire text (<c>per_person</c>, …).</summary>
public sealed record PushPrice(decimal Amount, string Currency, string Basis);

/// <summary>
/// What a push may say about an ad: only what the public sees. Price, station and pictures are there only while the ad is
/// <paramref name="Live"/>; the title of any other ad is for its advertiser alone.
/// </summary>
public sealed record PushListing(Guid Id, Guid AdvertiserId, bool Live, string? TitleEn, string? TitleMy, PushPrice? Price = null, string? Station = null, string? PictureEn = null, string? PictureMy = null, string? CoverPhoto = null)
{
    /// <summary>
    /// A chat shows the cover photo alone, or nothing: phones show it small beside the text, where the words on the
    /// picture for shared links cannot be read.
    /// </summary>
    public string? PictureFor(NotificationKind kind, NotificationLanguage language) =>
        kind == NotificationKind.MessageReceived ? CoverPhoto : language == NotificationLanguage.My ? PictureMy : PictureEn;
}

/// <summary>Ads owned by Listing and Search (adapter in Core.Api).</summary>
public interface INotificationListingDirectory
{
    /// <summary>Null when the ad is unknown or cannot be read now: the push then goes out without its details.</summary>
    Task<PushListing?> FindAsync(Guid listingId, bool withStation, CancellationToken cancellationToken);
}

/// <summary>Chat messages owned by Messaging (adapter in Core.Api).</summary>
public interface INotificationMessageDirectory
{
    /// <summary>
    /// The newest message the person has not read, as they would see it; null when there is none to show (read, deleted,
    /// from someone blocked) or it cannot be read now. Asked at the moment of sending, and kept nowhere.
    /// </summary>
    Task<string?> NewestUnreadAsync(Guid userId, Guid conversationId, CancellationToken cancellationToken);
}

public enum PushResult
{
    Sent,

    /// <summary>The token is no longer valid (app uninstalled, token rotated): the device is deleted.</summary>
    InvalidToken,

    Failed,
}

/// <summary>The push service (Firebase Cloud Messaging; off by default, ADR-0016).</summary>
public interface IPushSender
{
    /// <summary>False when push is not configured: nothing is sent and pushes are marked <see cref="PushStatus.Off"/>.</summary>
    bool Enabled { get; }

    Task<PushResult> SendAsync(PushMessage message, CancellationToken cancellationToken);
}

/// <summary>Account state owned by Profile (adapter in Core.Api).</summary>
public interface INotificationMemberDirectory
{
    /// <summary>True while the account's deletion is pending: nothing new is recorded for it.</summary>
    Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken);
}

public interface INotificationRepository
{
    /// <summary>Adds the notification unless one with the same source event exists; true when added.</summary>
    Task<bool> TryAddAsync(InboxNotification notification, CancellationToken cancellationToken);

    Task<IReadOnlyList<InboxNotification>> PageAsync(Guid userId, DateTimeOffset? beforeCreatedAt, Guid? beforeId, int limit, CancellationToken cancellationToken);

    Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken);

    Task<InboxNotification?> FindAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    Task<int> MarkAllReadAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<NotificationPreference?> FindPreferenceAsync(Guid userId, CancellationToken cancellationToken);

    void AddPreference(NotificationPreference preference);

    Task<PushDevice?> FindDeviceByTokenAsync(string token, CancellationToken cancellationToken);

    Task<IReadOnlyList<PushDevice>> DevicesAsync(Guid userId, CancellationToken cancellationToken);

    void AddDevice(PushDevice device);

    void RemoveDevice(PushDevice device);

    Task<int> RemoveDevicesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Deletes everything kept about the user (account deletion).</summary>
    Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Notifications whose push is due, marked as claimed (<c>push_claimed_at</c>) so no other pass takes them.</summary>
    Task<IReadOnlyList<InboxNotification>> ClaimDuePushesAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>Claims older than the lease (a dispatcher stopped mid-send) are settled as failed, never sent again.</summary>
    Task<int> FailStaleClaimsAsync(DateTimeOffset claimedBefore, CancellationToken cancellationToken);

    /// <summary>The still-claimed notifications among <paramref name="ids"/>, tracked, to settle after sending.</summary>
    Task<IReadOnlyList<InboxNotification>> ClaimedAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<int> RemoveDevicesByTokenAsync(IReadOnlyCollection<string> tokens, CancellationToken cancellationToken);

    Task<int> PushesSentSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken);

    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

public interface INotificationUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in one transaction and saves the tracked changes.</summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

public sealed class NotificationException : Exception
{
    public NotificationException()
    {
    }

    public NotificationException(string message)
        : base(message)
    {
    }

    public NotificationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public NotificationException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; } = "notification.error";
}
