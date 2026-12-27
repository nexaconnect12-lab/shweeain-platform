using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Application;

/// <summary>What a request looks for, as sent by the app (validated here against configuration and other contexts).</summary>
public sealed record CriteriaInput(
    IReadOnlyList<int>? StationIds,
    IReadOnlyList<string>? LineCodes,
    int? MaxDistanceM,
    decimal BudgetMax,
    PriceBasis BudgetBasis,
    decimal? MaxDeposit,
    IReadOnlyList<RoomType>? RoomTypes,
    IReadOnlyList<Arrangement>? Arrangements,
    IReadOnlyList<PropertyType>? PropertyTypes,
    IReadOnlyList<Cooking>? Cooking,
    int GroupSize,
    int? MaxSharing,
    DateOnly MoveIn,
    int FlexibleDays,
    int? LeaseMonths,
    IReadOnlyList<int>? PreferredAmenityIds,
    IReadOnlyList<int>? AreaIds);

/// <summary>A new or edited ad, as sent by the app.</summary>
public sealed record WantedRequest(
    WantedKind Kind,
    CriteriaInput? Criteria,
    Guid? LinkedListingId,
    IReadOnlyList<string>? AboutMe,
    IReadOnlyList<string>? LookingFor,
    string? DescriptionMy,
    string? DescriptionEn,
    IReadOnlyList<ContactChannel>? ContactChannels);

/// <summary>
/// Room Wanted and Roommate use cases (FR-WNT-01, FR-WNT-02, FR-RMT-01; ADR-0015). Ads are shown only to signed-in
/// users and never carry the owner's identity or contact values. Flagged text waits for a moderator, as for listings.
/// </summary>
public sealed class WantedService(
    IWantedRepository repository,
    IWantedUnitOfWork unitOfWork,
    IWantedContentScreen screen,
    IWantedListingDirectory listings,
    IWantedLocationDirectory locations,
    IWantedLifestyleCatalog lifestyle,
    IWantedAmenityCatalog amenities,
    IWantedMemberDirectory members,
    IWantedRetentionHolds holds,
    WantedOptions options,
    TimeProvider clock)
{
    private const int MyAdsLimit = 100;
    private const int ModerationLimit = 100;

    private static WantedDomainException NotFound => new("wanted.not_found", "Ad not found.");

    private WantedSettings Settings => options.Settings;

    public Task<MyWantedView> PostAsync(Guid ownerId, WantedRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            // The owner lock first: account closure takes it too, so a post cannot slip in after the closure has
            // hidden the owner's ads (Phase 15 security review L1).
            await repository.LockOwnerAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureMayShowAdsAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureOpenAdAllowedAsync(ownerId, ct).ConfigureAwait(false);
            var content = await BuildAsync(ownerId, request, existing: null, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var ad = WantedAd.Post(Guid.CreateVersion7(now), ownerId, options.CountryCode, request.Kind, content, Scan(content), now, Settings);
            repository.Add(ad);
            return await MyViewAsync(ad, ct).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task<WantedEdited> EditAsync(Guid ownerId, Guid id, long expectedVersion, WantedRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var ad = await FindMineAsync(ownerId, id, ct).ConfigureAwait(false) ?? throw NotFound;
            if (ad.Version != expectedVersion)
            {
                throw new WantedDomainException("wanted.concurrent_change", $"The ad was changed elsewhere (now version {ad.Version}); reload it.");
            }

            if (ad.Kind != request.Kind)
            {
                throw new WantedDomainException("wanted.kind_locked", "The kind of an ad cannot change; post a new one.");
            }

            var content = await BuildAsync(ownerId, request, ad, ct).ConfigureAwait(false);
            var held = ad.Edit(content, Scan(content), clock.GetUtcNow(), Settings);
            return new WantedEdited(await MyViewAsync(ad, ct).ConfigureAwait(false), held);
        }, cancellationToken);
    }

    public Task<MyWantedView> PauseAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, (ad, now, _) =>
        {
            ad.Pause(now);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<MyWantedView> ResumeAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, async (ad, now, ct) =>
        {
            await EnsureMayShowAdsAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureLinkedListingLiveAsync(ad, ct).ConfigureAwait(false);
            ad.Resume(now, Settings);
        }, cancellationToken);

    public Task<MyWantedView> MarkFoundAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, (ad, now, _) =>
        {
            ad.MarkFound(now);
            return Task.CompletedTask;
        }, cancellationToken);

    public Task<MyWantedView> ArchiveAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, (ad, now, _) =>
        {
            ad.Archive(now);
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>A corrected, rejected ad goes back to a moderator with what the screen finds in it now.</summary>
    public Task<MyWantedView> ResubmitAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, async (ad, now, ct) =>
        {
            await EnsureMayShowAdsAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureLinkedListingLiveAsync(ad, ct).ConfigureAwait(false);

            // A rejected ad is not open; going back to review makes it open again (Phase 15 code review M1).
            await repository.LockOwnerAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureOpenAdAllowedAsync(ownerId, ct).ConfigureAwait(false);
            ad.Resubmit(Scan(ad.DescriptionMy, ad.DescriptionEn), now, Settings);
        }, cancellationToken);

    /// <summary>A new validity (FR-LST-09 rules applied to requests): confirmed move-in date, cooldown, open-ads limit.</summary>
    public Task<MyWantedView> RepostAsync(Guid ownerId, Guid id, DateOnly? moveIn, CancellationToken cancellationToken) =>
        CommandAsync(ownerId, id, async (ad, now, ct) =>
        {
            if (WantedAd.IsDemand(ad.Kind))
            {
                EnsureMoveInInRange(moveIn ?? throw new WantedDomainException("wanted.move_in_required", "Confirm the move-in date to repost."));
            }

            if (ad.State is WantedState.Expired or WantedState.Found)
            {
                await repository.LockOwnerAsync(ownerId, ct).ConfigureAwait(false);
                await EnsureOpenAdAllowedAsync(ownerId, ct).ConfigureAwait(false);
            }

            await EnsureMayShowAdsAsync(ownerId, ct).ConfigureAwait(false);
            await EnsureLinkedListingLiveAsync(ad, ct).ConfigureAwait(false);
            ad.Repost(moveIn, now, Settings);
        }, cancellationToken);

    public Task DeleteAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var ad = await FindMineAsync(ownerId, id, ct).ConfigureAwait(false) ?? throw NotFound;
            ad.Delete(clock.GetUtcNow());
            return true;
        }, cancellationToken);

    public Task<IReadOnlyList<MyWantedView>> ListMineAsync(Guid ownerId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<MyWantedView>>(async ct =>
        {
            var ads = await repository.ListByOwnerAsync(ownerId, MyAdsLimit, ct).ConfigureAwait(false);
            var places = await PlacesAsync(ads, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return [.. ads.Select(a => MyView(a, places, now))];
        }, cancellationToken);

    public Task<MyWantedView?> GetMineAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<MyWantedView?>(async ct =>
            await FindMineAsync(ownerId, id, ct).ConfigureAwait(false) is { } ad ? await MyViewAsync(ad, ct).ConfigureAwait(false) : null,
            cancellationToken);

    /// <summary>
    /// Ads other signed-in users see (FR-WNT-02): live, within validity, freshest first. An existing tenant's ad shows
    /// only while its listing is live.
    /// </summary>
    public Task<WantedPage> BrowseAsync(Guid viewerId, WantedBrowseQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var limit = Math.Clamp(query.Limit, 1, options.BrowsePageSize);
            var page = await repository.BrowseAsync(options.CountryCode, query with { Limit = limit }, now, ct).ConfigureAwait(false);
            var shown = await WithLiveListingsAsync(page, ct).ConfigureAwait(false);
            var places = await PlacesAsync(shown, ct).ConfigureAwait(false);
            var last = page.Count == limit ? page[^1] : null;
            return new WantedPage([.. shown.Select(a => View(a, places, viewerId))], last?.FreshAt, last?.Id);
        }, cancellationToken);
    }

    /// <summary>One ad for a signed-in user: a visible one, or the viewer's own in any state; null otherwise.</summary>
    public Task<WantedView?> GetAsync(Guid viewerId, Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<WantedView?>(async ct =>
        {
            if (await repository.FindAsync(id, ct).ConfigureAwait(false) is not { DeletedAt: null } ad)
            {
                return null;
            }

            if (ad.OwnerId != viewerId && (!ad.IsVisible(clock.GetUtcNow()) || (await WithLiveListingsAsync([ad], ct).ConfigureAwait(false)).Count == 0))
            {
                return null;
            }

            return View(ad, await PlacesAsync([ad], ct).ConfigureAwait(false), viewerId);
        }, cancellationToken);

    /// <summary>
    /// Phase 17 (ADR-0017): the owner of a visible request and whether they take messages in the app; null when the
    /// request is not visible now. Only the Messaging adapter calls this; the owner ID never leaves the server.
    /// </summary>
    public Task<WantedMessageTarget?> FindMessageTargetAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<WantedMessageTarget?>(async ct =>
        {
            if (await repository.FindAsync(id, ct).ConfigureAwait(false) is not { DeletedAt: null } ad
                || !ad.IsVisible(clock.GetUtcNow())
                || (await WithLiveListingsAsync([ad], ct).ConfigureAwait(false)).Count == 0)
            {
                return null;
            }

            return new WantedMessageTarget(ad.OwnerId, ad.ContactChannels.Contains(ContactChannel.InAppChat));
        }, cancellationToken);

    /// <summary>
    /// The visible ads among <paramref name="ids"/>, in the given order (FR-WNT-02): the Search service finds the
    /// requests that fit a listing (ADR-0016), and this renders them. Unknown, hidden and expired IDs are left out.
    /// </summary>
    public Task<IReadOnlyList<WantedView>> GetBatchAsync(Guid viewerId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<WantedView>>(async ct =>
        {
            ArgumentNullException.ThrowIfNull(ids);
            if (ids.Count > options.BatchLimit)
            {
                throw new WantedDomainException("wanted.batch_too_large", $"Ask for at most {options.BatchLimit} requests at once.");
            }

            var found = await repository.ListVisibleAsync(options.CountryCode, [.. ids.Distinct()], clock.GetUtcNow(), ct).ConfigureAwait(false);
            var visible = await WithLiveListingsAsync(found, ct).ConfigureAwait(false);
            var byId = visible.ToDictionary(a => a.Id);
            var ordered = ids.Distinct().Where(byId.ContainsKey).Select(id => byId[id]).ToList();
            var places = await PlacesAsync(ordered, ct).ConfigureAwait(false);
            return [.. ordered.Select(a => View(a, places, viewerId))];
        }, cancellationToken);

    public Task<IReadOnlyDictionary<DateOnly, int>> CountPublishedPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.CountPublishedPerDayAsync(start, until, timeZone, ct), cancellationToken);

    public Task<IReadOnlyList<MyWantedView>> ListPendingReviewAsync(CancellationToken cancellationToken, int limit = ModerationLimit) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<MyWantedView>>(async ct =>
        {
            var ads = await repository.ListPendingReviewAsync(Math.Clamp(limit, 1, 200), ct).ConfigureAwait(false);
            var places = await PlacesAsync(ads, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return [.. ads.Select(a => MyView(a, places, now, mine: false))];
        }, cancellationToken);

    /// <summary>All ads for staff (not deleted), newest first.</summary>
    public Task<IReadOnlyList<FoundWantedAd>> SearchAsync(WantedSearch search, int limit, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<FoundWantedAd>>(async ct =>
        {
            var ads = await repository.SearchAsync(search, limit, ct).ConfigureAwait(false);
            var places = await PlacesAsync(ads, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return [.. ads.Select(a => new FoundWantedAd(a.OwnerId, MyView(a, places, now, mine: false)))];
        }, cancellationToken);

    /// <summary>An ad in any state, also one its poster deleted: a report case may still be about it (K-162).</summary>
    public Task<MyWantedView?> GetForModerationAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<MyWantedView?>(async ct =>
            await repository.FindAsync(id, ct).ConfigureAwait(false) is { } ad
                ? MyView(ad, await PlacesAsync([ad], ct).ConfigureAwait(false), clock.GetUtcNow(), mine: false)
                : null,
            cancellationToken);

    /// <summary>Who posted an ad, while it is stored, also a deleted one. For report intake and reading a case (K-162).</summary>
    public Task<Guid?> PosterOfAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct => (await repository.FindAsync(id, ct).ConfigureAwait(false))?.OwnerId, cancellationToken);

    /// <summary>Who posted an ad (not deleted), for moderators (Phase 20).</summary>
    public Task<Guid?> OwnerOfAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<Guid?>(async ct => await repository.FindAsync(id, ct).ConfigureAwait(false) is { DeletedAt: null } ad ? ad.OwnerId : null, cancellationToken);

    public Task ApproveAsync(Guid id, Guid moderatorId, CancellationToken cancellationToken) =>
        ModerateAsync(id, moderatorId, (ad, now) => ad.Approve(now, Settings), cancellationToken);

    public Task RejectAsync(Guid id, Guid moderatorId, CancellationToken cancellationToken) =>
        ModerateAsync(id, moderatorId, (ad, now) => ad.Reject(now), cancellationToken);

    /// <summary>
    /// Moderator removal (Phase 20, ADR-0018): the ad closes at once in any open state, as on account closure. An ad that
    /// is already closed gets <c>wanted.invalid_state</c>.
    /// </summary>
    public Task RemoveAsync(Guid id, Guid moderatorId, CancellationToken cancellationToken) =>
        ModerateAsync(id, moderatorId, (ad, now) => ad.Remove(now), cancellationToken);

    /// <summary>Whose removed ad it is; null when no moderator removed it or the owner deleted it (ADR-0025).</summary>
    public Task<Guid?> FindRemovedOwnerAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<Guid?>(async ct =>
            await repository.FindAsync(id, ct).ConfigureAwait(false) is { RemovedAt: not null, DeletedAt: null } ad ? ad.OwnerId : null, cancellationToken);

    /// <summary>
    /// Takes a removal back after an accepted appeal. True also when the ad is no longer removed (a repeated call); false
    /// when it is gone or the owner deleted it.
    /// </summary>
    public Task<bool> RestoreAsync(Guid id, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindAsync(id, ct).ConfigureAwait(false) is not { DeletedAt: null } ad)
            {
                return false;
            }

            if (ad.RemovedAt is not null)
            {
                await repository.LockOwnerAsync(ad.OwnerId, ct).ConfigureAwait(false);
                var open = await repository.CountOpenAsync(ad.OwnerId, ct).ConfigureAwait(false);
                ad.RestoreAfterAppeal(open < options.MaxOpenAds, clock.GetUtcNow());
            }

            return true;
        }, cancellationToken);

    /// <summary>How many of a person's ads (not deleted) are in each state (admin portal, Phase 20).</summary>
    public Task<IReadOnlyDictionary<WantedState, int>> CountByStateAsync(Guid ownerId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyDictionary<WantedState, int>>(async ct =>
        {
            var ads = await repository.ListAllByOwnerAsync(ownerId, ct).ConfigureAwait(false);
            return ads.Where(a => a.DeletedAt is null).GroupBy(a => a.State).ToDictionary(g => g.Key, g => g.Count());
        }, cancellationToken);

    /// <summary>Maintenance: Active ads past their validity become Expired. Returns how many.</summary>
    public Task<int> ExpireDueAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var due = await repository.DueForExpiryAsync(now, options.ExpiryBatchSize, ct).ConfigureAwait(false);
            return due.Count(a => a.ExpireIfDue(now));
        }, cancellationToken);

    /// <summary>Account deletion requested: the person's ads close at once (no new ones while it is pending).</summary>
    public Task<int> HideAllOfAsync(Guid ownerId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            await repository.LockOwnerAsync(ownerId, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var ads = await repository.ListByOwnerAsync(ownerId, int.MaxValue, ct).ConfigureAwait(false);
            return ads.Count(a => a.Withdraw(now));
        }, cancellationToken);

    /// <summary>
    /// Account deleted: the person's ads and their text are removed for good (PDPA). Ads with a report case are only
    /// closed; <see cref="EraseEndedAsync"/> erases them after the case.
    /// </summary>
    public Task<int> RemoveAllOfAsync(Guid ownerId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var ads = await repository.ListAllByOwnerAsync(ownerId, ct).ConfigureAwait(false);
            var held = ads.Count == 0 ? new HashSet<Guid>() : await holds.HeldAsync([.. ads.Select(a => a.Id)], ct).ConfigureAwait(false);
            foreach (var ad in ads)
            {
                if (held.Contains(ad.Id))
                {
                    ad.CloseForAccountDeletion(clock.GetUtcNow());
                }
                else
                {
                    repository.Remove(ad);
                }
            }

            return ads.Count;
        }, cancellationToken);

    /// <summary>
    /// Retention: erases ads deleted more than <paramref name="deletedAfter"/> ago and ads that ended and have not changed
    /// for <paramref name="endedAfter"/>, except those with a report case. Returns how many.
    /// </summary>
    public async Task<int> EraseEndedAsync(TimeSpan deletedAfter, TimeSpan endedAfter, int batchSize, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var (deletedBefore, endedBefore) = (now - deletedAfter, now - endedAfter);
        var erased = 0;
        Guid? after = null;
        while (true)
        {
            var page = await repository.ListErasableAsync(deletedBefore, endedBefore, after, batchSize, cancellationToken).ConfigureAwait(false);
            if (page.Count > 0)
            {
                var held = await holds.HeldAsync(page, cancellationToken).ConfigureAwait(false);
                var free = page.Where(id => !held.Contains(id)).ToArray();
                erased += await unitOfWork.ExecuteAsync(ct => repository.EraseAsync(free, deletedBefore, endedBefore, ct), cancellationToken).ConfigureAwait(false);
            }

            if (page.Count < batchSize)
            {
                return erased;
            }

            after = page[^1];
        }
    }

    /// <summary>
    /// All lifestyle options in display order, retired ones flagged: an ad may still carry a retired key and needs its
    /// name; only active ones are offered as choices (Phase 15 code review L7).
    /// </summary>
    public Task<IReadOnlyList<LifestyleItem>> GetLifestyleOptionsAsync(CancellationToken cancellationToken) =>
        lifestyle.GetAsync(cancellationToken);

    private async Task<WantedContent> BuildAsync(Guid ownerId, WantedRequest request, WantedAd? existing, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Kind))
        {
            throw new WantedDomainException("wanted.kind_invalid", "Unknown kind of ad.");
        }

        WantedCriteria? criteria = null;
        if (request.Criteria is { } c)
        {
            criteria = await BuildCriteriaAsync(c, existing?.Criteria, ct).ConfigureAwait(false);
        }

        if (request.LinkedListingId is { } listingId && listingId != existing?.LinkedListingId
            && !await listings.IsOwnLiveListingAsync(ownerId, listingId, ct).ConfigureAwait(false))
        {
            throw new WantedDomainException("wanted.listing_invalid", "Choose one of your own live listings.");
        }

        // Lifestyle items must be active, except those the ad already had (retired items stay valid on existing ads).
        var known = existing is null ? [] : existing.Lifestyle.AllKeys.ToHashSet(StringComparer.Ordinal);
        var catalog = await lifestyle.GetAsync(ct).ConfigureAwait(false);
        var active = catalog.Where(o => o.IsActive).Select(o => o.Key).ToHashSet(StringComparer.Ordinal);
        var items = Lifestyle.Create(request.AboutMe, request.LookingFor);
        if (items.AllKeys.Any(k => !active.Contains(k) && !known.Contains(k)))
        {
            throw new WantedDomainException("wanted.lifestyle_invalid", "Unknown lifestyle item.");
        }

        return new WantedContent(
            criteria,
            request.LinkedListingId,
            items,
            WantedText.Create(request.DescriptionMy, request.DescriptionEn, options.MaxDescriptionLength),
            request.ContactChannels ?? []);
    }

    private async Task<WantedCriteria> BuildCriteriaAsync(CriteriaInput c, WantedCriteria? current, CancellationToken ct)
    {
        var stationIds = (c.StationIds ?? []).Distinct().ToList();
        var lineCodes = (c.LineCodes ?? []).Select(l => l?.Trim().ToUpperInvariant() ?? string.Empty).Distinct().ToList();
        if (stationIds.Count > options.MaxStations)
        {
            throw new WantedDomainException("wanted.too_many_stations", $"Choose at most {options.MaxStations} stations.");
        }

        if (lineCodes.Count > options.MaxLines)
        {
            throw new WantedDomainException("wanted.too_many_lines", $"Choose at most {options.MaxLines} lines.");
        }

        if (c.MaxDistanceM is { } distance && !options.DistanceOptionsMeters.Contains(distance))
        {
            throw new WantedDomainException("wanted.distance_invalid", $"The walking distance is one of {string.Join(", ", options.DistanceOptionsMeters)} metres.");
        }

        // Stations and lines named again on an edit stay valid even if one has closed since; new ones must be open.
        var newStations = stationIds.Except(current?.StationIds ?? []).ToList();
        if (newStations.Count > 0)
        {
            var open = (await locations.GetOpenStationsAsync(newStations, ct).ConfigureAwait(false)).Select(s => s.StationId).ToHashSet();
            if (newStations.Any(id => !open.Contains(id)))
            {
                throw new WantedDomainException("wanted.station_invalid", "One of the stations is unknown or not open.");
            }
        }

        var newLines = lineCodes.Except(current?.LineCodes ?? [], StringComparer.Ordinal).ToList();
        if (newLines.Count > 0)
        {
            var known = await locations.GetLineCodesAsync(ct).ConfigureAwait(false);
            if (newLines.Any(l => !known.Contains(l)))
            {
                throw new WantedDomainException("wanted.line_invalid", "One of the lines is unknown.");
            }
        }

        // An app from before areas (or amenities) does not send them: an edit then keeps what the ad has.
        var areaIds = (c.AreaIds ?? current?.AreaIds ?? []).Distinct().ToList();
        var newAreas = areaIds.Except(current?.AreaIds ?? []).ToList();
        if (newAreas.Count > 0)
        {
            if (areaIds.Count > options.MaxAreas)
            {
                throw new WantedDomainException("wanted.too_many_areas", $"Choose at most {options.MaxAreas} areas.");
            }

            var offered = (await locations.GetAreasAsync(ct).ConfigureAwait(false)).Where(a => a.Offered).Select(a => a.AreaId).ToHashSet();
            if (!offered.IsSupersetOf(newAreas))
            {
                throw new WantedDomainException("wanted.area_invalid", "One of the areas is unknown or not offered.");
            }
        }

        var amenityIds = (c.PreferredAmenityIds ?? current?.PreferredAmenityIds ?? []).Distinct().ToList();
        var newAmenities = amenityIds.Except(current?.PreferredAmenityIds ?? []).ToList();
        if (newAmenities.Count > 0 && (amenityIds.Count > options.MaxAmenities
            || !(await amenities.ActiveIdsAsync(ct).ConfigureAwait(false)).IsSupersetOf(newAmenities)))
        {
            throw new WantedDomainException("wanted.amenities_invalid", $"Choose at most {options.MaxAmenities} amenities that are offered now.");
        }

        // A move-in date already on the ad may have passed; a new one must be from today.
        if (current?.MoveIn != c.MoveIn)
        {
            EnsureMoveInInRange(c.MoveIn);
        }

        return WantedCriteria.Create(
            stationIds, lineCodes, c.MaxDistanceM, Budget.Create(c.BudgetMax, options.Currency, c.BudgetBasis), c.MaxDeposit,
            c.RoomTypes, c.Arrangements, c.PropertyTypes, c.Cooking, c.GroupSize, c.MaxSharing, c.MoveIn, c.FlexibleDays, c.LeaseMonths,
            amenityIds, areaIds);
    }

    private void EnsureMoveInInRange(DateOnly moveIn)
    {
        var today = Today();
        if (moveIn < today || moveIn > today.AddDays(options.MoveInMaxDaysAhead))
        {
            throw new WantedDomainException("wanted.move_in_out_of_range", $"The move-in date is from today up to {options.MoveInMaxDaysAhead} days ahead.");
        }
    }

    private async Task EnsureOpenAdAllowedAsync(Guid ownerId, CancellationToken ct)
    {
        if (await repository.CountOpenAsync(ownerId, ct).ConfigureAwait(false) >= options.MaxOpenAds)
        {
            throw new WantedDomainException("wanted.open_ads_limit", $"You can have {options.MaxOpenAds} open ads at a time; close one first.");
        }
    }

    private async Task EnsureMayShowAdsAsync(Guid ownerId, CancellationToken ct)
    {
        if (await members.IsClosingAccountAsync(ownerId, ct).ConfigureAwait(false))
        {
            throw new WantedDomainException("wanted.account_closing", "Your account is being deleted; cancel the deletion to post or show ads.");
        }
    }

    private async Task EnsureLinkedListingLiveAsync(WantedAd ad, CancellationToken ct)
    {
        if (ad.LinkedListingId is { } listingId && !await listings.IsOwnLiveListingAsync(ad.OwnerId, listingId, ct).ConfigureAwait(false))
        {
            throw new WantedDomainException("wanted.listing_invalid", "The listing of this ad is no longer live; choose another one.");
        }
    }

    private HashSet<WantedReviewReason> Scan(WantedContent content) => Scan(content.Text.My, content.Text.En);

    /// <summary>The listing text screen plus the protected-attribute terms (`Wanted:ReviewTerms`).</summary>
    private HashSet<WantedReviewReason> Scan(string? my, string? en)
    {
        var reasons = new HashSet<WantedReviewReason>(screen.Scan(my, en));
        if (options.ReviewTermPattern is { } terms && new[] { my, en }.Any(t => t is not null && terms.IsMatch(t)))
        {
            reasons.Add(WantedReviewReason.ProtectedAttributeInText);
        }

        return reasons;
    }

    private Task<MyWantedView> CommandAsync(Guid ownerId, Guid id, Func<WantedAd, DateTimeOffset, CancellationToken, Task> command, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var ad = await FindMineAsync(ownerId, id, ct).ConfigureAwait(false) ?? throw NotFound;
            await command(ad, clock.GetUtcNow(), ct).ConfigureAwait(false);
            return await MyViewAsync(ad, ct).ConfigureAwait(false);
        }, cancellationToken);

    private Task<bool> ModerateAsync(Guid id, Guid moderatorId, Action<WantedAd, DateTimeOffset> decide, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var ad = await repository.FindAsync(id, ct).ConfigureAwait(false);
            if (ad is null || ad.DeletedAt is not null)
            {
                throw NotFound;
            }

            if (ad.OwnerId == moderatorId)
            {
                throw new WantedDomainException("wanted.own_ad", "Moderators do not decide on their own ads.");
            }

            decide(ad, clock.GetUtcNow());
            return true;
        }, cancellationToken);

    private async Task<WantedAd?> FindMineAsync(Guid ownerId, Guid id, CancellationToken ct) =>
        await repository.FindAsync(id, ct).ConfigureAwait(false) is { DeletedAt: null } ad && ad.OwnerId == ownerId ? ad : null;

    private async Task<IReadOnlyList<WantedAd>> WithLiveListingsAsync(IReadOnlyList<WantedAd> ads, CancellationToken ct)
    {
        var linked = ads.Where(a => a.LinkedListingId is not null).Select(a => a.LinkedListingId!.Value).ToList();
        if (linked.Count == 0)
        {
            return ads;
        }

        var live = await listings.LiveListingIdsAsync(linked, ct).ConfigureAwait(false);
        return [.. ads.Where(a => a.LinkedListingId is not { } l || live.Contains(l))];
    }

    /// <summary>The names of the stations and areas the ads ask for.</summary>
    private async Task<Places> PlacesAsync(IReadOnlyCollection<WantedAd> ads, CancellationToken ct)
    {
        var criteria = ads.Select(a => a.Criteria).OfType<WantedCriteria>().ToList();
        var ids = criteria.SelectMany(c => c.StationIds).Distinct().ToList();
        var stations = ids.Count == 0 ? [] : await locations.GetOpenStationsAsync(ids, ct).ConfigureAwait(false);
        var areas = criteria.TrueForAll(c => c.AreaIds.Count == 0) ? [] : await locations.GetAreasAsync(ct).ConfigureAwait(false);
        return new Places(stations.ToDictionary(s => s.StationId), areas.ToDictionary(a => a.AreaId));
    }

    private sealed record Places(IReadOnlyDictionary<int, StationInfo> Stations, IReadOnlyDictionary<int, AreaInfo> Areas);

    private async Task<MyWantedView> MyViewAsync(WantedAd ad, CancellationToken ct) =>
        MyView(ad, await PlacesAsync([ad], ct).ConfigureAwait(false), clock.GetUtcNow());

    private MyWantedView MyView(WantedAd ad, Places places, DateTimeOffset now, bool mine = true) =>
        new(
            View(ad, places, mine ? ad.OwnerId : Guid.Empty),
            ad.State,
            ad.Version,
            ad.ReviewFlags,
            mine ? ad.AllowedCommands(now, Settings) : [],
            ad.CreatedAt,
            ad.UpdatedAt,
            ad.PublishedAt,
            ad.ExpiresAt,
            mine ? ad.RepostAvailableAt(now, Settings) : null,
            ad.RepostCount,
            ad.RemovedAt);

    private static WantedView View(WantedAd ad, Places places, Guid viewerId)
    {
        var criteria = ad.Criteria;
        return new WantedView(
            ad.Id,
            ad.Kind,
            criteria is null
                ? null
                : new CriteriaView(
                    criteria,
                    [.. criteria.StationIds.Where(places.Stations.ContainsKey).Select(id => places.Stations[id]).Select(s => new StationView(s.StationId, s.NameEn, s.NameMy, s.LineCodes))],
                    [.. criteria.AreaIds.Where(places.Areas.ContainsKey).Select(id => places.Areas[id])]),
            ad.LinkedListingId,
            ad.Lifestyle,
            ad.DescriptionMy,
            ad.DescriptionEn,
            ad.ContactChannels,
            ad.FreshAt,
            ad.OwnerId == viewerId);
    }

    private DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }
}
