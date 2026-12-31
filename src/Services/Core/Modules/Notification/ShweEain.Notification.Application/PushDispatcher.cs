using ShweEain.Notification.Domain;

namespace ShweEain.Notification.Application;

/// <summary>What one dispatch pass did.</summary>
public sealed record DispatchResult(int Claimed, int Sent, int Postponed);

/// <summary>
/// Sends due pushes (ADR-0016) in three steps, so a database retry can never send a push twice and no row lock is held
/// while the push service is called:
/// 1. one short transaction claims the due rows and settles what needs no push (sender off, kind muted, no device,
///    quiet hours postpone, daily cap);
/// 2. the pushes are sent with no transaction open;
/// 3. a second short transaction settles them (sent or failed) and removes devices the push service rejected.
/// A claim left unsettled longer than <see cref="NotificationOptions.PushClaimLeaseSeconds"/> is settled as failed, not
/// sent again (at most once; the inbox always has the item). Daily saved searches go out as one digest push.
/// </summary>
public sealed class PushDispatcher(
    INotificationRepository repository,
    INotificationUnitOfWork unitOfWork,
    IPushSender sender,
    INotificationListingDirectory listings,
    INotificationMessageDirectory messages,
    NotificationOptions options,
    TimeProvider clock)
{
    private sealed record Device(string Token, DevicePlatform Platform, NotificationLanguage Language);

    private sealed record Outgoing(Guid PushId, IReadOnlyList<InboxNotification> Notifications, IReadOnlyList<Device> Devices, bool Digest, bool MessageText = false);

    private static readonly IReadOnlyDictionary<string, string> DigestData = new Dictionary<string, string>(StringComparer.Ordinal) { ["kind"] = "saved_search_digest" };
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZone);

    public async Task<DispatchResult> DispatchOnceAsync(CancellationToken cancellationToken)
    {
        var (claimed, postponed, outgoing) = await unitOfWork.ExecuteAsync(PlanAsync, cancellationToken).ConfigureAwait(false);
        if (outgoing.Count == 0)
        {
            return new DispatchResult(claimed, 0, postponed);
        }

        var delivered = new HashSet<Guid>();
        var invalidTokens = new HashSet<string>(StringComparer.Ordinal);
        var known = new Dictionary<(Guid, bool), PushListing?>();
        foreach (var push in outgoing)
        {
            // Read now, with no transaction open: price and picture are those of the moment it is sent.
            var ads = await ListingsAsync(push, known, cancellationToken).ConfigureAwait(false);
            var latest = push.Notifications[^1];
            var ad = ads.Count > 0 ? ads[0] : null;
            var data = push.Digest ? DigestData : PushTemplates.Data(latest);
            var text = push.MessageText && data.TryGetValue("conversationId", out var conversation)
                ? await messages.NewestUnreadAsync(latest.UserId, Guid.Parse(conversation), cancellationToken).ConfigureAwait(false)
                : null;
            foreach (var (token, platform, language) in push.Devices)
            {
                if (invalidTokens.Contains(token))
                {
                    continue;
                }

                var (title, body) = push.Digest
                    ? PushTemplates.Digest(push.Notifications.Select(PushTemplates.ListingId).Distinct().Count(), ads, language)
                    : PushTemplates.For(latest, language, ad, _zone, text);
                var picture = push.Digest ? null : language == NotificationLanguage.My ? ad?.PictureMy : ad?.PictureEn;
                var result = await sender.SendAsync(new PushMessage(token, platform, title, body, data, picture), cancellationToken).ConfigureAwait(false);
                if (result == PushResult.InvalidToken)
                {
                    invalidTokens.Add(token);
                }
                else if (result == PushResult.Sent)
                {
                    delivered.Add(push.PushId);
                }
            }
        }

        // Settling must not be skipped because the pass is being cancelled: the pushes have gone out.
        await unitOfWork.ExecuteAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var rows = (await repository.ClaimedAsync([.. outgoing.SelectMany(p => p.Notifications).Select(n => n.Id)], ct).ConfigureAwait(false)).ToDictionary(n => n.Id);
            foreach (var push in outgoing)
            {
                var ok = delivered.Contains(push.PushId);
                foreach (var id in push.Notifications.Select(n => n.Id))
                {
                    if (rows.TryGetValue(id, out var row))
                    {
                        row.SettlePush(ok ? PushStatus.Sent : PushStatus.Failed, now, ok ? push.PushId : null);
                    }
                }
            }

            if (invalidTokens.Count > 0)
            {
                await repository.RemoveDevicesByTokenAsync(invalidTokens, ct).ConfigureAwait(false);
            }

            return true;
        }, CancellationToken.None).ConfigureAwait(false);

        return new DispatchResult(claimed, delivered.Count, postponed);
    }

    private async Task<(int Claimed, int Postponed, List<Outgoing> Outgoing)> PlanAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await repository.FailStaleClaimsAsync(now.AddSeconds(-options.PushClaimLeaseSeconds), ct).ConfigureAwait(false);
        var due = await repository.ClaimDuePushesAsync(now, options.DispatchBatchSize, ct).ConfigureAwait(false);
        var outgoing = new List<Outgoing>();
        if (due.Count == 0)
        {
            return (0, 0, outgoing);
        }

        if (!sender.Enabled)
        {
            foreach (var notification in due)
            {
                notification.SettlePush(PushStatus.Off, now);
            }

            return (due.Count, 0, outgoing);
        }

        var schedule = options.Schedule();
        var postponed = 0;
        foreach (var group in due.GroupBy(n => n.UserId))
        {
            var preference = await repository.FindPreferenceAsync(group.Key, ct).ConfigureAwait(false) ?? NotificationPreference.Default(group.Key);
            var allowed = new List<InboxNotification>();
            foreach (var notification in group)
            {
                if (preference.AllowsPush(notification.Kind))
                {
                    allowed.Add(notification);
                }
                else
                {
                    notification.SettlePush(PushStatus.Muted, now);
                }
            }

            if (allowed.Count == 0)
            {
                continue;
            }

            var devices = (await repository.DevicesAsync(group.Key, ct).ConfigureAwait(false)).Select(d => new Device(d.Token, d.Platform, d.Language)).ToList();
            if (devices.Count == 0)
            {
                allowed.ForEach(n => n.SettlePush(PushStatus.NoDevice, now));
                continue;
            }

            if (schedule.IsQuiet(now))
            {
                var until = schedule.QuietEnds(now);
                allowed.ForEach(n => n.PostponePush(until));
                postponed += allowed.Count;
                continue;
            }

            var left = options.MaxPushesPerDay - await repository.PushesSentSinceAsync(group.Key, schedule.StartOfDay(now), ct).ConfigureAwait(false);
            // Messages of one conversation that waited together (quiet hours) go out as one push.
            foreach (var together in allowed.Where(n => n.PushStatus == PushStatus.Pending).GroupBy(Subject))
            {
                var notification = together.Last();
                if (InboxNotification.CountsTowardsCap(notification.Kind) && left-- <= 0)
                {
                    notification.SettlePush(PushStatus.Capped, now);
                    continue;
                }

                outgoing.Add(new Outgoing(Guid.CreateVersion7(now), [.. together], devices, Digest: false, MessageText: notification.Kind == NotificationKind.MessageReceived && preference.MessageText));
            }

            var digest = allowed.Where(n => n.PushStatus == PushStatus.Digest).ToList();
            if (digest.Count > 0)
            {
                if (left <= 0)
                {
                    digest.ForEach(n => n.SettlePush(PushStatus.Capped, now));
                    continue;
                }

                outgoing.Add(new Outgoing(Guid.CreateVersion7(now), digest, devices, Digest: true));
            }
        }

        return (due.Count, postponed, outgoing);
    }

    /// <summary>The conversation of a chat message; every other notification stands alone.</summary>
    private static string Subject(InboxNotification notification) =>
        notification.Kind == NotificationKind.MessageReceived && PushTemplates.Data(notification).TryGetValue("conversationId", out var conversation)
            ? conversation
            : notification.Id.ToString();

    /// <summary>The ads a push is about that its reader may be told of; for a digest the first few that are live.</summary>
    private async Task<IReadOnlyList<PushListing>> ListingsAsync(Outgoing push, Dictionary<(Guid, bool), PushListing?> known, CancellationToken cancellationToken)
    {
        var found = new List<PushListing>();
        var ids = push.Digest ? push.Notifications.Select(PushTemplates.ListingId).Distinct() : [PushTemplates.ListingId(push.Notifications[^1])];
        foreach (var id in ids.OfType<Guid>())
        {
            var withStation = !push.Digest && push.Notifications[^1].Kind == NotificationKind.SavedSearchMatch;
            if (!known.TryGetValue((id, withStation), out var listing))
            {
                listing = await listings.FindAsync(id, withStation, cancellationToken).ConfigureAwait(false);
                known[(id, withStation)] = listing;
            }

            if (listing is not null && (listing.Live || (!push.Digest && listing.AdvertiserId == push.Notifications[^1].UserId)))
            {
                found.Add(listing);
            }

            if (found.Count == PushTemplates.DigestRooms)
            {
                break;
            }
        }

        return found;
    }

    /// <summary>Deletes inbox items older than <see cref="NotificationOptions.RetentionDays"/>.</summary>
    public Task<int> CleanUpAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.DeleteOlderThanAsync(clock.GetUtcNow().AddDays(-options.RetentionDays), ct), cancellationToken);
}
