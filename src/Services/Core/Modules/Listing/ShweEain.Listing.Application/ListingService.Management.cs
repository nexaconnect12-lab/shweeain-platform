using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Application;

/// <summary>One listing in the advertiser's My Ads list (FR-LST-08, Phase 14).</summary>
public sealed record MyListingSummary(
    Guid Id,
    long Version,
    ListingState State,
    string? TitleMy,
    string? TitleEn,
    Guid? CoverPhotoId,
    decimal PriceAmount,
    string Currency,
    PriceBasis PriceBasis,
    DateOnly AvailableFrom,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RepostedAt,
    int RepostCount,
    DateTimeOffset? AvailabilityConfirmedAt,
    DateTimeOffset? RepostAvailableAt,
    bool ExpiresSoon,
    IReadOnlyList<ReviewReason> ReviewReasons,
    IReadOnlyList<ListingCommand> Commands,
    int Views,
    DateTimeOffset UpdatedAt,
    long Number,
    DateTimeOffset? AnswerBy,
    bool PausedWithoutAnswer);

/// <summary>A listing as its advertiser edits it: the summary and the wizard document (with the decrypted unit number).</summary>
public sealed record MyListingDetail(MyListingSummary Summary, DraftDocument Document);

/// <summary>The outcome of an edit: the listing now, and whether the edit was held for review and why.</summary>
public sealed record MyListingEdited(MyListingDetail Listing, bool HeldForReview, IReadOnlyList<ReviewReason> ReviewReasons);

public sealed record MyListingHistoryItem(DateTimeOffset At, ListingAction Action, ListingState StateAfter, IReadOnlyList<string> Changes, decimal? PriceAmount);

public sealed record MyListingStats(DateOnly From, DateOnly To, IReadOnlyList<DailyStat> Days, int TotalViews, int TotalShares);

/// <summary>
/// My Ads (FR-LST-07…10, Phase 14): the advertiser's listings with what they may do next, edits of published listings
/// (screened like a publish; a risky edit is held for review, ADR-0014), lifecycle commands that load the advertiser's
/// standing themselves, history, statistics and the expiry reminder.
/// </summary>
public sealed partial class ListingService
{
    /// <summary>Most listings My Ads returns.</summary>
    public const int MyListingsLimit = 200;

    /// <summary>Days of views shown in My Ads.</summary>
    public const int SummaryViewDays = 30;

    public const int MaxStatsDays = 365;

    private const int HistoryLimit = 500;

    private static readonly HashSet<ReviewReason> EditRiskReasons =
    [
        ReviewReason.ContactDetailsInText, ReviewReason.LinkInText, ReviewReason.UnitNumberInText, ReviewReason.PossibleDuplicate,
    ];

    public Task<IReadOnlyList<MyListingSummary>> ListMineAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<MyListingSummary>>(async ct =>
        {
            var listings = await repository.ListOwnAsync(advertiserId, MyListingsLimit, ct).ConfigureAwait(false);
            var views = listings.Count == 0
                ? new Dictionary<Guid, int>()
                : await repository.ViewTotalsAsync([.. listings.Select(l => l.Id)], StatsToday().AddDays(1 - SummaryViewDays), ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return [.. listings.Select(l => Summary(l, now, views.GetValueOrDefault(l.Id)))];
        }, cancellationToken);

    /// <summary>Null when the listing does not exist, is not the advertiser's, is a draft or was deleted.</summary>
    public Task<MyListingDetail?> GetMineAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is not { } listing)
            {
                return null;
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            return await DetailAsync(listing, property, ct).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>
    /// Applies the editable parts of <paramref name="document"/>: text, contact channels, photos and the offer terms. The
    /// address, unit number, property, rooms and arrangement are fixed once published and are taken from the listing,
    /// whatever the document says (a different arrangement is refused). <paramref name="expectedVersion"/> is the
    /// version the client loaded. A live listing whose new text or photos the screen flags is held for review.
    /// </summary>
    public Task<MyListingEdited> EditMineAsync(Guid advertiserId, Guid listingId, long expectedVersion, DraftDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var listing = await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) ?? throw NotFound;
            if (listing.Version != expectedVersion)
            {
                throw new ListingDomainException("listing.concurrent_change", $"The listing was changed elsewhere (now version {listing.Version}); reload it.");
            }

            // A moderator approves what they saw: no changes while it is being reviewed (security review M2).
            if (listing.State == ListingState.PendingReview)
            {
                throw new ListingDomainException("listing.invalid_state", "The listing is being reviewed; it can be changed after the decision.");
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, true, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            var now = clock.GetUtcNow();
            var changes = new List<string>();
            var reasons = new HashSet<ReviewReason>();

            var text = document.Text ?? new DraftText();
            if (string.IsNullOrWhiteSpace(text.TitleMy) && string.IsNullOrWhiteSpace(text.TitleEn))
            {
                throw new ListingDomainException("listing.title_required", "Add a title in Myanmar or English.");
            }

            if (listing.SetText(Title(new ListingText(text.TitleMy, text.TitleEn, null, null)), Description(new ListingText(null, null, text.DescriptionMy, text.DescriptionEn)), now))
            {
                changes.Add(ListingChange.Text);
                reasons.UnionWith(ListingContentScreen.Scan(text.TitleMy, text.TitleEn, text.DescriptionMy, text.DescriptionEn));
            }

            if (listing.SetContactChannels(document.ContactChannels ?? [], now))
            {
                changes.Add(ListingChange.Contact);
            }

            await ApplyPhotosAsync(listing, document.PhotoIds ?? [], changes, reasons, now, ct).ConfigureAwait(false);

            var terms = await ToTermsAsync(property, EditedOffer(listing, document.Offer), listing.Offer.AmenityIds, ct).ConfigureAwait(false);
            var compliance = listing.IsLive ? await EvaluateAsync(listing, property, terms, ct).ConfigureAwait(false) : null;
            changes.AddRange(listing.ChangeOffer(property, terms, compliance, now, options.ToSettings()));
            if (changes.Contains(ListingChange.Availability))
            {
                EnsureAvailableFromInRange(terms.Lease.AvailableFrom, allowPast: true);
            }

            if (changes.Count == 0)
            {
                return new MyListingEdited(await DetailAsync(listing, property, ct).ConfigureAwait(false), false, []);
            }

            listing.RecordEdit(changes, now);
            var contentChanged = changes.Contains(ListingChange.Text) || changes.Contains(ListingChange.Photos);
            if (options.ReviewMode == ListingReviewMode.All && contentChanged)
            {
                reasons.Add(ReviewReason.ReviewAll);
            }

            var needsReview = options.ReviewMode switch
            {
                ListingReviewMode.All => contentChanged,
                ListingReviewMode.None => false,
                _ => reasons.Any(EditRiskReasons.Contains),
            };

            // An active listing is hidden at once; a hidden one keeps the reasons, and goes to review when it would be
            // shown again by resume, repost or resubmission (security review H1).
            var hold = needsReview && listing.State is ListingState.Active or ListingState.Paused or ListingState.Expired or ListingState.Rented or ListingState.Rejected;
            if (hold && listing.State == ListingState.Active)
            {
                listing.HoldForReview([.. reasons.Union(compliance?.Flags ?? new HashSet<ReviewReason>())], now);
            }
            else if (hold)
            {
                listing.FlagForReview(reasons, now);
            }

            WriteEvents(listing, property);
            var detail = await DetailAsync(listing, property, ct).ConfigureAwait(false);
            return new MyListingEdited(detail, hold, hold ? [.. reasons.Order()] : []);
        }, cancellationToken);
    }

    /// <summary>Paused → Active with the advertiser's current standing.</summary>
    public async Task ResumeMineAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        await ResumeAsync(advertiserId, listingId, await RequireStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// "Still available": confirms it, and shows an ad again that was paused because the question was not answered
    /// (with the checks of <see cref="ResumeMineAsync"/>).
    /// </summary>
    public async Task ConfirmMineAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken)
    {
        var standing = await RequireStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false);
        await RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            if (!listing.PausedWithoutAnswer)
            {
                listing.ConfirmAvailability(now);
                return;
            }

            var compliance = await EvaluateAsync(listing, property, listing.Offer.ToTerms(), ct).ConfigureAwait(false);
            listing.Resume(property, new PublishContext(now, standing, options.ToSettings(), compliance, ReviewBeforeShowing(listing)));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Repost with the advertiser's current standing (FR-LST-09).</summary>
    public async Task RepostMineAsync(Guid advertiserId, Guid listingId, RepostCommand command, CancellationToken cancellationToken) =>
        await RepostAsync(advertiserId, listingId, command, await RequireStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Sends a rejected listing back after the advertiser corrected it. A moderator rejected it, so a moderator sees it
    /// again: it waits for review unless reviews are off (<see cref="ListingReviewMode.None"/>).
    /// </summary>
    public async Task ResubmitMineAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken)
    {
        var standing = await RequireStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false);
        await RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            EnsureNotDeleted(listing);
            await EnsureOfferIsFreeAsync(listing, ct).ConfigureAwait(false);
            var compliance = await EvaluateAsync(listing, property, listing.Offer.ToTerms(), ct).ConfigureAwait(false);
            listing.Resubmit(property, new PublishContext(now, standing, options.ToSettings(), compliance, options.ReviewMode != ListingReviewMode.None));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes the listing from My Ads (<see cref="ListingAggregate.DeleteByAdvertiser"/>); a draft listing is deleted outright.</summary>
    public Task DeleteMineAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, now, _) =>
        {
            if (listing.State == ListingState.Draft)
            {
                repository.Remove(listing);
            }
            else
            {
                listing.DeleteByAdvertiser(now);
            }

            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>The summary of one of the advertiser's listings (after a command); null like <see cref="GetMineAsync"/>.</summary>
    public Task<MyListingSummary?> GetMySummaryAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is not { } listing)
            {
                return null;
            }

            var views = await repository.ViewTotalsAsync([listing.Id], StatsToday().AddDays(1 - SummaryViewDays), ct).ConfigureAwait(false);
            return Summary(listing, clock.GetUtcNow(), views.GetValueOrDefault(listing.Id));
        }, cancellationToken);

    /// <summary>
    /// Phase 15 (matching Room Wanted requests): the state of one of the advertiser's own listings while it is live, as
    /// the search indexer sees it; null when it is not theirs or not live.
    /// </summary>
    public Task<ListingSnapshot?> GetOwnLiveSnapshotAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<ListingSnapshot?>(async ct =>
        {
            if (await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is not { } listing
                || !await repository.IsActiveAsync(listingId, clock.GetUtcNow(), ct).ConfigureAwait(false))
            {
                return null;
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            return ListingSnapshot.From(listing, property);
        }, cancellationToken);

    /// <summary>Phase 15: whether a listing is the advertiser's own and live now (a roommate ad of an existing tenant links one).</summary>
    public Task<bool> IsOwnLiveListingAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
            await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is not null
            && await repository.IsActiveAsync(listingId, clock.GetUtcNow(), ct).ConfigureAwait(false), cancellationToken);

    /// <summary>Phase 15: which of <paramref name="listingIds"/> are live now (at most a page of IDs).</summary>
    public Task<IReadOnlySet<Guid>> LiveListingIdsAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listingIds);
        return unitOfWork.ExecuteAsync<IReadOnlySet<Guid>>(async ct =>
        {
            var ids = listingIds.Distinct().ToList();
            return ids.Count == 0 ? new HashSet<Guid>() : (await repository.ActiveIdsAsync(ids, clock.GetUtcNow(), ct).ConfigureAwait(false)).ToHashSet();
        }, cancellationToken);
    }

    /// <summary>The listing's history, newest first (FR-LST-10); null when not the advertiser's listing.</summary>
    public Task<IReadOnlyList<MyListingHistoryItem>?> GetMyHistoryAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<MyListingHistoryItem>?>(async ct =>
        {
            if (await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is null)
            {
                return null;
            }

            var entries = await repository.ListHistoryAsync(listingId, HistoryLimit, ct).ConfigureAwait(false);
            return [.. entries.Select(e => new MyListingHistoryItem(e.At, e.Action, e.StateAfter, e.Changes, e.PriceAmount))];
        }, cancellationToken);

    /// <summary>Daily views and shares of the last <paramref name="days"/> days, today included, with zero days filled in.</summary>
    public Task<MyListingStats?> GetMyStatsAsync(Guid advertiserId, Guid listingId, int days, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await FindMineAsync(advertiserId, listingId, ct).ConfigureAwait(false) is null)
            {
                return null;
            }

            var to = StatsToday();
            var from = to.AddDays(1 - Math.Clamp(days, 1, MaxStatsDays));
            var stored = (await repository.ListDailyStatsAsync(listingId, from, ct).ConfigureAwait(false)).ToDictionary(s => s.Day);
            var all = new List<DailyStat>();
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                all.Add(stored.GetValueOrDefault(day) ?? new DailyStat(day, 0, 0));
            }

            return new MyListingStats(from, to, all, all.Sum(d => d.Views), all.Sum(d => d.Shares));
        }, cancellationToken);

    /// <summary>For share counting: whether anyone can see the listing now.</summary>
    public Task<bool> IsPubliclyActiveAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.IsActiveAsync(listingId, clock.GetUtcNow(), ct), cancellationToken);

    /// <summary>Writes counts collected by <see cref="ListingStatsRecorder"/>.</summary>
    public Task SaveStatsAsync(IReadOnlyCollection<DailyStatDelta> deltas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        return deltas.Count == 0
            ? Task.CompletedTask
            : unitOfWork.ExecuteAsync(async ct =>
            {
                await repository.AddDailyStatsAsync(deltas, ct).ConfigureAwait(false);
                return true;
            }, cancellationToken);
    }

    /// <summary>Deletes daily counts older than <see cref="ListingOptions.StatsRetentionDays"/>.</summary>
    public Task<int> PurgeOldStatsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.DeleteDailyStatsBeforeAsync(StatsToday().AddDays(-options.StatsRetentionDays), ct), cancellationToken);

    /// <summary>
    /// Raises the expiry reminder (FR-LST-07) for listings expiring within <see cref="ListingOptions.ExpiryReminderDays"/>,
    /// one batch per call, each listing in its own transaction like <see cref="ExpireDueAsync"/>. Returns how many.
    /// </summary>
    public async Task<int> RemindOfExpiringAsync(CancellationToken cancellationToken)
    {
        if (options.ExpiryReminderDays == 0)
        {
            return 0;
        }

        var window = options.ExpiryReminderWindow;
        return await EachAsync(
            ct => repository.DueForExpiryReminderAsync(clock.GetUtcNow(), window, options.ExpiryBatchSize, ct),
            listing => listing.RemindOfExpiryIfDue(clock.GetUtcNow(), window), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asks advertisers whether their room is still available, and pauses the ads of those who did not answer in time: one
    /// batch of each per call, each listing in its own transaction like <see cref="ExpireDueAsync"/>. Returns how many.
    /// </summary>
    public async Task<(int Asked, int Paused)> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        if (options.AvailabilityCheck is not { } check)
        {
            return (0, 0);
        }

        var settings = options.ToSettings();
        var paused = await EachAsync(
            ct => repository.UnansweredSinceAsync(clock.GetUtcNow() - check.AnswerWithin, clock.GetUtcNow(), options.ExpiryBatchSize, ct),
            listing => listing.PauseIfUnanswered(clock.GetUtcNow(), check), cancellationToken).ConfigureAwait(false);
        var asked = await EachAsync(
            ct => repository.DueForAvailabilityCheckAsync(clock.GetUtcNow(), check, settings.Zone.Id, options.ExpiryBatchSize, ct),
            listing => listing.AskAvailabilityIfDue(clock.GetUtcNow(), check, settings), cancellationToken).ConfigureAwait(false);
        return (asked, paused);
    }

    /// <summary>Changes each listing found in its own transaction; one that changed meanwhile waits for the next run.</summary>
    private async Task<int> EachAsync(
        Func<CancellationToken, Task<IReadOnlyList<Guid>>> find, Func<ListingAggregate, bool> change, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var id in await unitOfWork.ExecuteAsync(find, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                count += await unitOfWork.ExecuteAsync(async ct =>
                {
                    if (await repository.FindListingAsync(id, ct).ConfigureAwait(false) is not { } listing || !change(listing))
                    {
                        return false;
                    }

                    WriteEvents(listing, null);
                    return true;
                }, cancellationToken).ConfigureAwait(false) ? 1 : 0;
            }
            catch (ListingDomainException ex) when (ex.Code == "listing.concurrent_change")
            {
                // The next run looks again.
            }
        }

        return count;
    }

    private async Task<ListingAggregate?> FindMineAsync(Guid advertiserId, Guid listingId, CancellationToken ct) =>
        await repository.FindListingAsync(listingId, ct).ConfigureAwait(false) is { } listing
            && listing.AdvertiserId == advertiserId && listing.State != ListingState.Draft && listing.DeletedAt is null
            ? listing
            : null;

    private static void EnsureNotDeleted(ListingAggregate listing)
    {
        if (listing.DeletedAt is not null)
        {
            throw NotFound;
        }
    }

    private async Task<AdvertiserStanding> RequireStandingAsync(Guid advertiserId, CancellationToken ct) =>
        await advertisers.GetStandingAsync(advertiserId, ct).ConfigureAwait(false)
        ?? throw new ListingDomainException("listing.advertiser_required", "Set up an advertiser profile first.");

    /// <summary>
    /// A move-in date the advertiser sets or confirms must be at most <see cref="ListingOptions.AvailableFromMaxDaysAhead"/>
    /// days ahead and, for a repost, not in the past (security review L4: no dates that game "available now").
    /// </summary>
    private void EnsureAvailableFromInRange(DateOnly availableFrom, bool allowPast)
    {
        var today = StatsToday();
        if ((!allowPast && availableFrom < today) || availableFrom > today.AddDays(options.AvailableFromMaxDaysAhead))
        {
            throw new ListingDomainException("listing.available_from_out_of_range", $"Choose a move-in date from today up to {options.AvailableFromMaxDaysAhead} days ahead.");
        }
    }

    /// <summary>Whether showing the listing again needs a moderator: an edit made while it was hidden was flagged.</summary>
    private bool ReviewBeforeShowing(ListingAggregate listing) =>
        options.ReviewMode != ListingReviewMode.None && listing.ReviewFlags.Any(ListingAggregate.HoldReasons.Contains);

    private DateOnly StatsToday()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.StatsTimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }

    /// <summary>Only the advertiser's own photos; photos new to the listing are checked for copies of other advertisers' photos.</summary>
    private async Task ApplyPhotosAsync(ListingAggregate listing, IReadOnlyList<Guid> photoIds, List<string> changes, HashSet<ReviewReason> reasons, DateTimeOffset now, CancellationToken ct)
    {
        // The limit may have been lowered since: an ad keeps the photos it has, but gets no more.
        if (photoIds.Count > Math.Max(options.MaxPhotos, listing.PhotoIds.Count))
        {
            throw new ListingDomainException("listing.photos_invalid", $"Up to {options.MaxPhotos} photos.");
        }

        var added = photoIds.Except(listing.PhotoIds).ToList();
        var found = added.Count == 0 ? [] : await media.FindOwnPhotosAsync(listing.AdvertiserId, added, ct).ConfigureAwait(false);
        if (found.Count != added.Distinct().Count())
        {
            throw new ListingDomainException("listing.photo_not_found", "A photo was deleted or is not yours; remove it and save again.");
        }

        if (!listing.SetPhotos(photoIds, now))
        {
            return;
        }

        changes.Add(ListingChange.Photos);
        if (found.Count > 0 && await media.UploadedByOthersAsync(listing.AdvertiserId, [.. found.Select(f => f.ContentHash)], ct).ConfigureAwait(false))
        {
            reasons.Add(ReviewReason.PossibleDuplicate);
        }
    }

    /// <summary>The offer from the document, with the listing's rooms and arrangement (fixed once published).</summary>
    private static OfferInput EditedOffer(ListingAggregate listing, DraftOffer? o)
    {
        var offer = listing.Offer;
        if (o is null)
        {
            throw new ListingDomainException("listing.field_required", "The offer is required.");
        }

        // The document lists the offered rooms in order (ToDocument); other room choices are refused, not ignored.
        if ((o.Arrangement is { } arrangement && arrangement != offer.Arrangement)
            || (o.RoomIndexes is { } indexes && offer.Arrangement != Arrangement.EntireProperty && !indexes.SequenceEqual(Enumerable.Range(0, offer.RoomIds.Count))))
        {
            throw new ListingDomainException("listing.offer_identity_locked", "The rooms and arrangement of a published listing cannot change; create a new listing instead.");
        }

        if (o.PriceAmount is not { } amount || o.PriceBasis is not { } basis || o.AvailableFrom is not { } availableFrom)
        {
            throw new ListingDomainException("listing.field_required", "The rent, what it covers and the date it is available from are required.");
        }

        return new OfferInput(
            offer.Arrangement,
            offer.RoomIds,
            amount,
            offer.Price.Money.Currency,
            basis,
            new DepositTerms(o.Deposit?.Status ?? TermsStatus.Unknown, o.Deposit?.Amount, o.Deposit?.Months),
            new AgentFeeTerms(o.AgentFee?.Status ?? TermsStatus.Unknown, o.AgentFee?.Amount),
            new UtilitiesTerms(o.Utilities?.Status ?? UtilitiesStatus.Unknown, o.Utilities?.Amount),
            new Occupancy(Known.From(o.MaxOccupancy), Known.From(o.CurrentOccupants)),
            new LeaseTerms(availableFrom, Known.From(o.MinLeaseMonths), Known.From(o.MaxLeaseMonths)),
            new HouseRules(o.Cooking ?? CookingPolicy.Unknown, o.Smoking ?? HouseRulePolicy.Unknown, o.Visitors ?? HouseRulePolicy.Unknown, o.Pets ?? HouseRulePolicy.Unknown, o.ForGender ?? OfferGender.Unknown),
            o.AmenityIds ?? []);
    }

    private MyListingSummary Summary(ListingAggregate l, DateTimeOffset now, int views)
    {
        var settings = options.ToSettings();
        var price = l.Offer.Price;
        var expiresSoon = options.ExpiryReminderDays > 0 && l.State is ListingState.Active or ListingState.Paused
            && l.ExpiresAt is { } expiresAt && expiresAt > now && expiresAt - now <= options.ExpiryReminderWindow;
        var showReasons = l.State is ListingState.PendingReview or ListingState.Rejected;
        return new MyListingSummary(
            l.Id,
            l.Version,
            l.State,
            l.Title?.My,
            l.Title?.En,
            l.PhotoIds.Count > 0 ? l.PhotoIds[0] : null,
            price.Money.Amount,
            price.Money.Currency,
            price.Basis,
            l.Offer.Lease.AvailableFrom,
            l.PublishedAt,
            l.ExpiresAt,
            l.RepostedAt,
            l.RepostCount,
            l.AvailabilityConfirmedAt,
            l.RepostAvailableAt(now, settings),
            expiresSoon,
            showReasons ? l.ReviewFlags : [],
            l.AllowedCommands(now, settings),
            views,
            l.UpdatedAt,
            l.Number,
            l.State == ListingState.Active && l.AvailabilityAskedAt is { } askedAt && options.AvailabilityCheck is { } check ? askedAt + check.AnswerWithin : null,
            l.PausedWithoutAnswer);
    }

    private async Task<MyListingDetail> DetailAsync(ListingAggregate listing, Property property, CancellationToken ct)
    {
        var views = await repository.ViewTotalsAsync([listing.Id], StatsToday().AddDays(1 - SummaryViewDays), ct).ConfigureAwait(false);
        return new MyListingDetail(Summary(listing, clock.GetUtcNow(), views.GetValueOrDefault(listing.Id)), ToDocument(listing, property));
    }

    /// <summary>The listing as a wizard document, so the app edits it with the wizard's own screens.</summary>
    private DraftDocument ToDocument(ListingAggregate listing, Property property)
    {
        var offer = listing.Offer;
        var rooms = property.Rooms.Where(r => offer.RoomIds.Contains(r.Id)).OrderBy(r => r.Id).ToList();
        return new DraftDocument
        {
            CountryCode = property.CountryCode,
            PostalCode = property.Address.PostalCode,
            UnitNumber = property.UnitNumberProtected is { } unit ? unitNumbers.Unprotect(unit) : null,
            Property = new DraftProperty
            {
                PropertyType = property.PropertyType,
                FlatType = property.FlatType,
                FloorAreaSqm = property.FloorAreaSqm.AsNullable(),
                OwnerStaying = property.OwnerStaying,
                OtherOccupants = property.OtherOccupants.AsNullable(),
            },
            Rooms = [.. rooms.Select(r => new DraftRoom
            {
                RoomType = r.RoomType,
                BathroomType = r.BathroomType,
                BedType = r.BedType,
                Furnishing = r.Furnishing,
                MaxOccupancy = r.MaxOccupancy.AsNullable(),
            })],
            Offer = new DraftOffer
            {
                Arrangement = offer.Arrangement,
                RoomIndexes = offer.Arrangement == Arrangement.EntireProperty ? null : [.. Enumerable.Range(0, rooms.Count)],
                PriceAmount = offer.Price.Money.Amount,
                PriceBasis = offer.Price.Basis,
                Deposit = new DraftDeposit { Status = offer.Deposit.Status, Amount = offer.Deposit.Amount, Months = offer.Deposit.Months },
                AgentFee = new DraftAmount { Status = offer.AgentFee.Status, Amount = offer.AgentFee.Amount },
                Utilities = new DraftUtilities { Status = offer.Utilities.Status, Amount = offer.Utilities.Amount },
                MaxOccupancy = offer.Occupancy.Max.AsNullable(),
                CurrentOccupants = offer.Occupancy.Current.AsNullable(),
                AvailableFrom = offer.Lease.AvailableFrom,
                MinLeaseMonths = offer.Lease.MinMonths.AsNullable(),
                MaxLeaseMonths = offer.Lease.MaxMonths.AsNullable(),
                Cooking = offer.Rules.Cooking,
                Smoking = offer.Rules.Smoking,
                Visitors = offer.Rules.Visitors,
                Pets = offer.Rules.Pets,
                ForGender = offer.Rules.ForGender,
                AmenityIds = [.. offer.AmenityIds],
            },
            Text = new DraftText
            {
                TitleMy = listing.Title?.My,
                TitleEn = listing.Title?.En,
                DescriptionMy = listing.Description?.My,
                DescriptionEn = listing.Description?.En,
            },
            ContactChannels = [.. listing.ContactChannels],
            PhotoIds = [.. listing.PhotoIds],
        };
    }
}
