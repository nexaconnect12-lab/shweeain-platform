using System.Globalization;
using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>The inbox, preferences and devices of signed-in users, and recording of incoming events (ADR-0016).</summary>
public sealed class NotificationService(
    INotificationRepository repository,
    INotificationUnitOfWork unitOfWork,
    INotificationMemberDirectory members,
    NotificationOptions options,
    TimeProvider clock)
{
    /// <summary>
    /// Records an incoming event; idempotent by source event. Nothing is recorded for an account being deleted. A daily
    /// saved search waits for the next digest; everything else is due now (the dispatcher applies quiet hours).
    /// </summary>
    public async Task<bool> RecordAsync(IncomingNotification incoming, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        if (await members.IsClosingAccountAsync(incoming.UserId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var now = clock.GetUtcNow();
        var due = incoming.Daily ? options.Schedule().NextDigest(now) : now;
        var notification = InboxNotification.Create(Guid.CreateVersion7(now), incoming.UserId, incoming.Kind, incoming.SourceEventId, incoming.Data, incoming.Daily, now, due);
        return await unitOfWork.ExecuteAsync(ct => repository.TryAddAsync(notification, ct), cancellationToken).ConfigureAwait(false);
    }

    public Task<InboxPage> InboxAsync(Guid userId, string? cursor, CancellationToken cancellationToken)
    {
        DateTimeOffset? before = null;
        Guid? beforeId = null;
        if (cursor is not null)
        {
            if (!TryReadCursor(cursor, out var at, out var id))
            {
                throw new NotificationException("notification.invalid_cursor", "The cursor is invalid.");
            }

            (before, beforeId) = (at, id);
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            var items = await repository.PageAsync(userId, before, beforeId, options.InboxPageSize + 1, ct).ConfigureAwait(false);
            var more = items.Count > options.InboxPageSize;
            var page = more ? items.Take(options.InboxPageSize).ToList() : [.. items];
            var unread = await repository.UnreadCountAsync(userId, ct).ConfigureAwait(false);
            return new InboxPage(page, more ? WriteCursor(page[^1].CreatedAt, page[^1].Id) : null, unread);
        }, cancellationToken);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.UnreadCountAsync(userId, ct), cancellationToken);

    /// <summary>False when the item is not the user's.</summary>
    public Task<bool> MarkReadAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindAsync(userId, id, ct).ConfigureAwait(false) is not { } notification)
            {
                return false;
            }

            notification.MarkRead(clock.GetUtcNow());
            return true;
        }, cancellationToken);

    public Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.MarkAllReadAsync(userId, clock.GetUtcNow(), ct), cancellationToken);

    public Task<NotificationPreference> PreferencesAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct => await repository.FindPreferenceAsync(userId, ct).ConfigureAwait(false) ?? NotificationPreference.Default(userId), cancellationToken);

    public Task<NotificationPreference> ChangePreferencesAsync(Guid userId, bool? pushEnabled, bool? savedSearchAlerts, bool? wantedAlerts, bool? expiryReminders, bool? messages, bool? messageText, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var preference = await repository.FindPreferenceAsync(userId, ct).ConfigureAwait(false);
            if (preference is null)
            {
                preference = NotificationPreference.Default(userId);
                repository.AddPreference(preference);
            }

            preference.Change(pushEnabled, savedSearchAlerts, wantedAlerts, expiryReminders, messages, messageText, clock.GetUtcNow());
            return preference;
        }, cancellationToken);

    /// <summary>
    /// Registers this app install's push token for the user (a token seen before moves to them: one phone, a new
    /// sign-in). Beyond <see cref="NotificationOptions.MaxDevicesPerUser"/> the least recently seen device is dropped.
    /// </summary>
    public Task RegisterDeviceAsync(Guid userId, string token, DevicePlatform platform, NotificationLanguage language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length < 20 || token.Length > options.MaxTokenLength || !token.All(IsTokenChar))
        {
            throw new NotificationException("notification.token_invalid", $"A push token is 20–{options.MaxTokenLength} letters, digits, '-', '_' or ':'.");
        }

        return unitOfWork.ExecuteAsync(async ct =>
        {
            if (await members.IsClosingAccountAsync(userId, ct).ConfigureAwait(false))
            {
                throw new NotificationException("notification.account_closing", "This account is being deleted.");
            }

            var now = clock.GetUtcNow();
            if (await repository.FindDeviceByTokenAsync(token, ct).ConfigureAwait(false) is { } existing)
            {
                existing.Refresh(userId, platform, language, now);
            }
            else
            {
                repository.AddDevice(PushDevice.Register(Guid.CreateVersion7(now), userId, token, platform, language, now));
            }

            var devices = await repository.DevicesAsync(userId, ct).ConfigureAwait(false);
            foreach (var stale in devices.Where(d => d.Token != token).OrderByDescending(d => d.LastSeenAt).Skip(options.MaxDevicesPerUser - 1))
            {
                repository.RemoveDevice(stale);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>The FCM registration token alphabet.</summary>
    private static bool IsTokenChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':';

    /// <summary>Removes the token if it is the user's (sign-out). Idempotent.</summary>
    public Task UnregisterDeviceAsync(Guid userId, string token, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindDeviceByTokenAsync(token, ct).ConfigureAwait(false) is { } device && device.UserId == userId)
            {
                repository.RemoveDevice(device);
            }

            return true;
        }, cancellationToken);

    /// <summary>Account deletion requested: no more pushes (devices removed). The inbox stays until the account goes.</summary>
    public Task StopPushesAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.RemoveDevicesAsync(userId, ct), cancellationToken);

    public Task RemoveAllOfAsync(Guid userId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.RemoveAllOfAsync(userId, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    internal static string WriteCursor(DateTimeOffset createdAt, Guid id) =>
        createdAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + "_" + id.ToString("N");

    internal static bool TryReadCursor(string cursor, out DateTimeOffset createdAt, out Guid id)
    {
        createdAt = default;
        id = default;
        var parts = cursor.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParseExact(parts[1], "N", out id))
        {
            return false;
        }

        createdAt = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}
