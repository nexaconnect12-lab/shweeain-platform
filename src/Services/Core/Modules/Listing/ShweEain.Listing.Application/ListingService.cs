using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Application;

public sealed record CreatePropertyCommand(Guid AdvertiserId, string CountryCode, string PostalCode, PropertyDetails Details, IReadOnlyList<RoomDetails> Rooms);

public sealed record CreatedProperty(Guid PropertyId, IReadOnlyList<Guid> RoomIds);

/// <summary>The offer as the advertiser states it. The price currency must be the country's currency.</summary>
public sealed record OfferInput(
    Arrangement Arrangement,
    IReadOnlyList<Guid> RoomIds,
    decimal PriceAmount,
    string Currency,
    PriceBasis PriceBasis,
    DepositTerms Deposit,
    AgentFeeTerms AgentFee,
    UtilitiesTerms Utilities,
    Occupancy Occupancy,
    LeaseTerms Lease,
    HouseRules Rules,
    IReadOnlyList<int> AmenityIds,
    FloorLevel Floor = FloorLevel.Unknown);

public sealed record ListingText(string? TitleMy, string? TitleEn, string? DescriptionMy, string? DescriptionEn);

public sealed record CreateDraftCommand(Guid AdvertiserId, Guid PropertyId, OfferInput Offer, ListingText? Text, IReadOnlyCollection<ContactChannel> ContactChannels);

public sealed record RepostCommand(decimal PriceAmount, string Currency, PriceBasis PriceBasis, DateOnly AvailableFrom);

public enum PublicListingOutcome
{
    Found,
    NotFound,
    Gone,
}

/// <param name="AreaId">The area an ended listing was in, so its page can offer others there.</param>
public sealed record PublicListingResult(PublicListingOutcome Outcome, PublicListingView? Listing = null, int? AreaId = null);

/// <summary><c>Live</c>: online now, so everybody may see it.</summary>
public sealed record ListingSummary(Guid Id, Guid AdvertiserId, bool Live, string? TitleEn, string? TitleMy, PricePayload Price, DateTimeOffset UpdatedAt, Guid? CoverPhotoId);

/// <summary>
/// What anyone may see of an active listing (no advertiser ID, contact details, unit number or review data).
/// <see cref="Advertiser"/> is null when the advertiser's profile is not known (Phase 12 composes it).
/// Of a home that may be a single household's own, <see cref="Street"/> and <see cref="Building"/> are null and
/// <see cref="Town"/> stands for them (K-33); moderators get the full address.
/// <see cref="Views"/> is null while there are fewer than <see cref="ListingOptions.PublicViewsFrom"/>.
/// </summary>
public sealed record PublicListingView(ListingSnapshot Snapshot, string PostalCode, string? Block, string? Street, string? Building, string? DescriptionMy, string? DescriptionEn, IReadOnlyList<string> ContactChannels, PublicAdvertiserInfo? Advertiser = null, TownName? Town = null, long Number = 0, int? Views = null)
{
    /// <summary>Photo IDs in display order (the snapshot's list); the first is the cover.</summary>
    public IReadOnlyList<Guid> PhotoIds => Snapshot.PhotoIds ?? [];
}

/// <summary>
/// Listing use cases (DOMAIN_MODEL.md §1). Each command runs in one transaction: it loads the aggregates, lets them
/// decide, writes the resulting integration events to the outbox and commits (ADR-0005). The advertiser ID comes from
/// the caller's identity (Phase 11); a listing or property of another advertiser is reported as not found.
/// </summary>
public sealed partial class ListingService(
    IListingRepository repository,
    IListingUnitOfWork unitOfWork,
    ILocationDirectory location,
    IListingReferenceData reference,
    IAdvertiserDirectory advertisers,
    IListingMediaDirectory media,
    IListingRetentionHolds holds,
    IListingTextScreen screen,
    IUnitNumberProtector unitNumbers,
    ListingOptions options,
    TimeProvider clock)
{
    private static readonly ListingDomainException NotFound = new("listing.not_found", "Listing not found.");

    /// <summary>Optional correlation ID copied into event envelopes.</summary>
    public string? CorrelationId { get; set; }

    public Task<CreatedProperty> CreatePropertyAsync(CreatePropertyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var country = await RequireCountryAsync(command.CountryCode, ct).ConfigureAwait(false);
            var postal = await location.FindPostalAddressAsync(country.Code, command.PostalCode, ct).ConfigureAwait(false)
                ?? throw new ListingDomainException("listing.postal_code_not_found", "The postal code was not found.");

            var now = clock.GetUtcNow();
            var property = Property.Create(
                Guid.CreateVersion7(now),
                command.AdvertiserId,
                country.Code,
                command.Details,
                PropertyAddress.Create(postal.PostalCode, postal.Block, postal.Street, postal.Building),
                GeoPoint.Create(postal.Latitude, postal.Longitude),
                now);
            var roomIds = command.Rooms.Select(details => property.AddRoom(Guid.CreateVersion7(now), details, now).Id).ToList();
            repository.Add(property);
            return new CreatedProperty(property.Id, roomIds);
        }, cancellationToken);
    }

    public Task<Guid> CreateDraftAsync(CreateDraftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var property = await RequirePropertyAsync(command.AdvertiserId, command.PropertyId, false, ct).ConfigureAwait(false);
            var terms = await ToTermsAsync(property, command.Offer, null, ct).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            var listing = ListingAggregate.CreateDraft(Guid.CreateVersion7(now), property, terms, now);
            if (command.Text is { } text)
            {
                listing.SetText(Title(text), Description(text), now);
            }

            listing.SetContactChannels(command.ContactChannels, now);
            repository.Add(listing);
            return listing.Id;
        }, cancellationToken);
    }

    public Task SetTextAsync(Guid advertiserId, Guid listingId, ListingText text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RunAsync(advertiserId, listingId, false, (listing, property, now, _) =>
        {
            listing.SetText(Title(text), Description(text), now);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>Changes the offer; live listings are checked again (INV-06, INV-07, INV-08).</summary>
    public Task ChangeOfferAsync(Guid advertiserId, Guid listingId, OfferInput offer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(offer);
        return RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            var terms = await ToTermsAsync(property, offer, listing.Offer.AmenityIds, ct).ConfigureAwait(false);
            var compliance = listing.IsLive ? await EvaluateAsync(listing, property, terms, ct).ConfigureAwait(false) : null;
            listing.ChangeOffer(property, terms, compliance, now, options.ToSettings());
        }, cancellationToken);
    }

    /// <summary>Publishes a draft (INV-01, INV-02, INV-06, INV-07, INV-09, INV-11).</summary>
    public Task SubmitAsync(Guid advertiserId, Guid listingId, AdvertiserStanding advertiser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(advertiser);
        return RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            await EnsureOfferIsFreeAsync(listing, ct).ConfigureAwait(false);
            var compliance = await EvaluateAsync(listing, property, listing.Offer.ToTerms(), ct).ConfigureAwait(false);
            listing.Submit(property, new PublishContext(now, advertiser, options.ToSettings(), compliance));
        }, cancellationToken);
    }

    public Task PauseAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, now, _) => Sync(() => listing.Pause(now)), cancellationToken);

    public Task ResumeAsync(Guid advertiserId, Guid listingId, AdvertiserStanding advertiser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(advertiser);
        return RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            var compliance = await EvaluateAsync(listing, property, listing.Offer.ToTerms(), ct).ConfigureAwait(false);
            listing.Resume(property, new PublishContext(now, advertiser, options.ToSettings(), compliance, ReviewBeforeShowing(listing)));
        }, cancellationToken);
    }

    public Task MarkRentedAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, now, _) => Sync(() => listing.MarkRented(now)), cancellationToken);

    public Task ConfirmAvailabilityAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, now, _) => Sync(() => listing.ConfirmAvailability(now)), cancellationToken);

    public Task ArchiveAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, now, _) => Sync(() => listing.Archive(now)), cancellationToken);

    /// <summary>Repost with confirmed price and availability (INV-02, INV-03, INV-04, INV-06).</summary>
    public Task RepostAsync(Guid advertiserId, Guid listingId, RepostCommand command, AdvertiserStanding advertiser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(advertiser);
        return RunAsync(advertiserId, listingId, true, async (listing, property, now, ct) =>
        {
            var country = await RequireCountryAsync(property.CountryCode, ct).ConfigureAwait(false);
            var currency = string.IsNullOrEmpty(command.Currency) ? country.CurrencyCode : CheckCurrency(country, command.Currency);
            var price = Price.Create(Money.Create(command.PriceAmount, currency), command.PriceBasis, PricePeriod.Monthly);
            EnsureAvailableFromInRange(command.AvailableFrom, allowPast: false);
            var confirmation = new RepostConfirmation(price, command.AvailableFrom);
            if (listing.State != ListingState.Active)
            {
                await EnsureOfferIsFreeAsync(listing, ct).ConfigureAwait(false);
            }

            var terms = listing.Offer.ToTerms() with { Price = price, Lease = listing.Offer.Lease with { AvailableFrom = command.AvailableFrom } };
            var compliance = await EvaluateAsync(listing, property, terms, ct).ConfigureAwait(false);
            listing.Repost(property, confirmation, new PublishContext(now, advertiser, options.ToSettings(), compliance, ReviewBeforeShowing(listing)));
        }, cancellationToken);
    }

    public Task DeleteDraftAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(advertiserId, listingId, false, (listing, _, _, _) =>
        {
            listing.EnsureDeletable();
            repository.Remove(listing);
            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>
    /// The advertiser asked to delete their account: their active listings are paused (hidden from search). Paused
    /// listings stay paused if the deletion is cancelled; the advertiser resumes them. Safe to repeat. Returns how many
    /// were paused. Every listing is tried even when one fails (each has its own transaction); failures are then
    /// thrown together so the caller knows to retry.
    /// </summary>
    /// <exception cref="AggregateException">One or more listings could not be paused.</exception>
    public async Task<int> WithdrawAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken)
    {
        var paused = 0;
        List<Exception>? failures = null;
        foreach (var (id, state) in await repository.ListByAdvertiserAsync(advertiserId, cancellationToken).ConfigureAwait(false))
        {
            if (state != ListingState.Active)
            {
                continue;
            }

            try
            {
                await RunAsync(advertiserId, id, false, (listing, _, now, _) => Sync(() =>
                {
                    if (listing.State == ListingState.Active)
                    {
                        listing.Pause(now);
                        paused++;
                    }
                }), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                (failures ??= []).Add(ex);
            }
        }

        return failures is null ? paused : throw new AggregateException($"{failures.Count} listings of the advertiser could not be paused.", failures);
    }

    /// <summary>
    /// The advertiser's account is deleted: wizard drafts and draft listings are deleted, every other listing is closed
    /// (<see cref="ListingAggregate.CloseForAccountDeletion"/>, which takes it out of search) and then erased with its
    /// history and property. Listings with a report case stay, closed and without unit number, until the case is erased
    /// (<see cref="EraseEndedAsync"/>). Safe to repeat. Returns how many listings changed.
    /// </summary>
    public async Task<int> CloseAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken)
    {
        await unitOfWork.ExecuteAsync(ct => repository.DeleteDraftsOfAsync(advertiserId, ct), cancellationToken).ConfigureAwait(false);
        await unitOfWork.ExecuteAsync(ct => repository.EraseUnitNumbersOfAsync(advertiserId, ct), cancellationToken).ConfigureAwait(false);
        var changed = 0;
        foreach (var (id, state) in await repository.ListByAdvertiserAsync(advertiserId, cancellationToken).ConfigureAwait(false))
        {
            if (state is ListingState.Archived or ListingState.Removed)
            {
                continue;
            }

            await RunAsync(advertiserId, id, false, (listing, _, now, _) => Sync(() =>
            {
                if (listing.State == ListingState.Draft)
                {
                    repository.Remove(listing);
                }
                else
                {
                    listing.CloseForAccountDeletion(now);
                }
            }), cancellationToken).ConfigureAwait(false);
            changed++;
        }

        var closed = await repository.ListByAdvertiserAsync(advertiserId, cancellationToken).ConfigureAwait(false);
        await EraseUnheldAsync([.. closed.Select(l => l.ListingId)], DateTimeOffset.MaxValue, cancellationToken).ConfigureAwait(false);
        await unitOfWork.ExecuteAsync(ct => repository.MarkOwnerDeletedAsync(advertiserId, clock.GetUtcNow(), ct), cancellationToken).ConfigureAwait(false);
        await unitOfWork.ExecuteAsync(ct => repository.DeleteUnusedPropertiesOfAsync(advertiserId, ct), cancellationToken).ConfigureAwait(false);
        return changed;
    }

    /// <summary>
    /// Retention: erases listings the advertiser deleted more than <paramref name="deletedAfter"/> ago and listings that
    /// ended and have not changed for <paramref name="endedAfter"/>, except those with a report case. Returns how many.
    /// </summary>
    public async Task<int> EraseEndedAsync(TimeSpan deletedAfter, TimeSpan endedAfter, int batchSize, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var (deletedBefore, endedBefore) = (now - deletedAfter, now - endedAfter);
        var unchangedSince = deletedBefore > endedBefore ? deletedBefore : endedBefore;
        var erased = 0;
        Guid? after = null;
        while (true)
        {
            var page = await repository.ListErasableAsync(deletedBefore, endedBefore, after, batchSize, cancellationToken).ConfigureAwait(false);
            if (page.Count > 0)
            {
                erased += await EraseUnheldAsync(page, unchangedSince, cancellationToken).ConfigureAwait(false);
            }

            if (page.Count < batchSize)
            {
                return erased;
            }

            after = page[^1]; // held listings stay behind the cursor, so they never block later ones
        }
    }

    private async Task<int> EraseUnheldAsync(IReadOnlyCollection<Guid> listingIds, DateTimeOffset unchangedSince, CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0)
        {
            return 0;
        }

        var held = await holds.HeldAsync(listingIds, cancellationToken).ConfigureAwait(false);
        var free = listingIds.Where(id => !held.Contains(id)).ToArray();
        return free.Length == 0
            ? 0
            : await unitOfWork.ExecuteAsync(ct => repository.EraseListingsAsync(free, unchangedSince, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The advertiser of a listing that has been public (published at least once and not now in review or rejected);
    /// null otherwise, so blocking cannot probe listings nobody could see (blocking, Profile module).
    /// </summary>
    public async Task<Guid?> FindPublishedAdvertiserAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var listing = await repository.FindListingAsync(listingId, cancellationToken).ConfigureAwait(false);
        return listing is { PublishedAt: not null, State: not (ListingState.Draft or ListingState.PendingReview or ListingState.Rejected) }
            ? listing.AdvertiserId
            : null;
    }

    /// <summary>Moderator approval of a listing held for review. Called only through <see cref="ListingModerationService"/>.</summary>
    internal Task ApproveAsync(Guid listingId, AdvertiserStanding advertiser, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(advertiser);
        return RunAsync(null, listingId, true, async (listing, property, now, ct) =>
        {
            var compliance = await EvaluateAsync(listing, property, listing.Offer.ToTerms(), ct).ConfigureAwait(false);
            listing.Approve(property, new PublishContext(now, advertiser, options.ToSettings(), compliance));
        }, cancellationToken);
    }

    /// <summary>Moderator rejection of a listing held for review.</summary>
    internal Task RejectAsync(Guid listingId, CancellationToken cancellationToken) =>
        RunAsync(null, listingId, false, (listing, _, now, _) => Sync(() => listing.Reject(now)), cancellationToken);

    /// <summary>How many listings (not drafts) of one advertiser are in each state (admin portal, Phase 20).</summary>
    internal Task<IReadOnlyDictionary<ListingState, int>> CountByStateAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyDictionary<ListingState, int>>(async ct =>
        {
            var listings = await repository.ListByAdvertiserAsync(advertiserId, ct).ConfigureAwait(false);
            return listings.GroupBy(l => l.State).ToDictionary(g => g.Key, g => g.Count());
        }, cancellationToken);

    /// <summary>Moderation removal (no advertiser check).</summary>
    internal Task RemoveAsync(Guid listingId, string reasonCode, CancellationToken cancellationToken) =>
        RunAsync(null, listingId, false, (listing, _, now, _) => Sync(() => listing.Remove(reasonCode, now)), cancellationToken);

    /// <summary>Moderation takes one photo out (no advertiser check).</summary>
    internal Task RemovePhotoAsync(Guid listingId, Guid photoId, CancellationToken cancellationToken) =>
        RunAsync(null, listingId, false, (listing, _, now, _) => Sync(() => listing.RemovePhotoByModerator(photoId, now)), cancellationToken);

    /// <summary>
    /// Expires listings whose validity has elapsed (INV-05), at most one batch per call, each in its own transaction so a
    /// listing being edited at the same time is skipped (and picked up next run) instead of rolling back the batch.
    /// Returns how many expired.
    /// </summary>
    public async Task<int> ExpireDueAsync(CancellationToken cancellationToken)
    {
        var due = await unitOfWork.ExecuteAsync(
            ct => repository.DueForExpiryAsync(clock.GetUtcNow(), options.ExpiryBatchSize, ct), cancellationToken).ConfigureAwait(false);
        var expired = 0;
        foreach (var id in due)
        {
            try
            {
                var done = await unitOfWork.ExecuteAsync(async ct =>
                {
                    var listing = await repository.FindListingAsync(id, ct).ConfigureAwait(false);
                    if (listing is null || !listing.ExpireIfDue(clock.GetUtcNow()))
                    {
                        return false;
                    }

                    WriteEvents(listing, null);
                    return true;
                }, cancellationToken).ConfigureAwait(false);
                expired += done ? 1 : 0;
            }
            catch (ListingDomainException ex) when (ex.Code == "listing.concurrent_change")
            {
                // Changed by someone else meanwhile; the next run sees the new state.
            }
        }

        return expired;
    }

    /// <summary>Versions for search reconciliation (DOMAIN_EVENTS.md §7), one page at a time in ID order.</summary>
    public Task<IReadOnlyList<ListingVersion>> ListVersionsAsync(Guid? after, Guid? through, int limit, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.ListVersionsAsync(after, through, Math.Clamp(limit, 1, 10_000), ct), cancellationToken);

    /// <summary>One listing's version (null when missing or a draft), to re-check a reconciliation finding just before acting.</summary>
    public Task<ListingVersion?> FindVersionAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.FindVersionAsync(listingId, ct), cancellationToken);

    /// <summary>
    /// Writes the current state of each listing to the outbox again without changing it (<c>listing.snapshot_republished</c>
    /// or <c>listing.hidden_republished</c>, same aggregate version), so search can repair a missed or lost event. One
    /// transaction per batch of <see cref="RepublishBatchSize"/>; drafts, missing listings and active listings whose
    /// property cannot be found are skipped and counted, so one bad row never stops a rebuild.
    /// </summary>
    public async Task<RepublishResult> RepublishAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listingIds);
        var (written, skipped) = (0, 0);
        foreach (var batch in listingIds.Distinct().Chunk(RepublishBatchSize))
        {
            var (w, s) = await unitOfWork.ExecuteAsync(async ct =>
            {
                var (bw, bs) = (0, 0);
                foreach (var id in batch)
                {
                    var listing = await repository.FindListingAsync(id, ct).ConfigureAwait(false);
                    if (listing is null || listing.State == ListingState.Draft)
                    {
                        bs++;
                        continue;
                    }

                    var visible = listing.State == ListingState.Active;
                    var property = visible ? await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false) : null;
                    if (visible && property is null)
                    {
                        bs++;
                        continue;
                    }

                    repository.AddOutbox(IntegrationEvents.Republished(listing, property, clock.GetUtcNow(), CorrelationId));
                    bw++;
                }

                return (bw, bs);
            }, cancellationToken).ConfigureAwait(false);
            (written, skipped) = (written + w, skipped + s);
        }

        return new RepublishResult(written, skipped);
    }

    /// <summary>Listings republished per transaction.</summary>
    public const int RepublishBatchSize = 100;

    /// <summary>Title, price and state of one listing in any state but draft, for texts about it; null when there is none.</summary>
    public Task<ListingSummary?> FindSummaryAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
            await repository.FindListingAsync(listingId, ct).ConfigureAwait(false) is { } listing && listing.State != ListingState.Draft
                ? new ListingSummary(
                    listing.Id,
                    listing.AdvertiserId,
                    listing.State == ListingState.Active && listing.ExpiresAt > clock.GetUtcNow(),
                    listing.Title?.En,
                    listing.Title?.My,
                    new PricePayload(listing.Offer.Price.Money.Amount, listing.Offer.Price.Money.Currency, WireText.Of(listing.Offer.Price.Basis), WireText.Of(listing.Offer.Price.Period)),
                    listing.UpdatedAt,
                    listing.PhotoIds.Count > 0 ? listing.PhotoIds[0] : null)
                : null, cancellationToken);

    /// <summary>Public detail: active listings only; 404 for drafts and hidden ones, 410 once no longer available.</summary>
    /// <summary>The listing as anyone may see it, with what is public about its advertiser (read after the listing transaction).</summary>
    public async Task<PublicListingResult> GetPublicListingAsync(Guid listingId, CancellationToken cancellationToken)
    {
        Guid advertiserId = default;
        var hideAddress = false;
        (string Country, string PostalCode)? endedAt = null;
        var result = await unitOfWork.ExecuteAsync(async ct =>
        {
            var listing = await repository.FindListingAsync(listingId, ct).ConfigureAwait(false);
            if (listing is null)
            {
                return new PublicListingResult(PublicListingOutcome.NotFound);
            }

            var gone = listing.State is ListingState.Rented or ListingState.Expired or ListingState.Archived or ListingState.Removed
                || (listing.State == ListingState.Active && listing.ExpiresAt <= clock.GetUtcNow());
            if (gone)
            {
                // Only of ads that ended normally: nothing about one that was removed, or closed with its owner's account.
                if (listing.State is not (ListingState.Archived or ListingState.Removed) && listing.DeletedAt is null
                    && await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false) is { } ended)
                {
                    endedAt = (ended.CountryCode, ended.Address.PostalCode);
                }

                return new PublicListingResult(PublicListingOutcome.Gone);
            }

            if (listing.State != ListingState.Active)
            {
                return new PublicListingResult(PublicListingOutcome.NotFound);
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            var views = (await repository.ViewTotalsAsync([listing.Id], StatsToday().AddDays(-options.StatsRetentionDays), ct).ConfigureAwait(false)).GetValueOrDefault(listing.Id);
            var view = ViewOf(listing, property) with { Views = views >= options.PublicViewsFrom ? views : null };
            advertiserId = listing.AdvertiserId;
            hideAddress = property.MayBeSingleHome;
            return new PublicListingResult(PublicListingOutcome.Found, view);
        }, cancellationToken).ConfigureAwait(false);

        if (result.Listing is not { } found)
        {
            return endedAt is { } place
                ? result with { AreaId = (await location.FindTownAsync(place.Country, place.PostalCode, cancellationToken).ConfigureAwait(false))?.AreaId }
                : result;
        }

        if (hideAddress)
        {
            found = found with
            {
                Block = null,
                Street = null,
                Building = null,
                Town = await location.FindTownAsync(found.Snapshot.CountryCode, found.PostalCode, cancellationToken).ConfigureAwait(false),
            };
        }

        var advertiser = await advertisers.FindPublicAsync(advertiserId, found.ContactChannels, cancellationToken).ConfigureAwait(false);
        return result with { Listing = found with { Advertiser = advertiser } };
    }

    private static PublicListingView ViewOf(ListingAggregate listing, Property property) => new(
        ListingSnapshot.From(listing, property),
        property.Address.PostalCode,
        property.Address.Block,
        property.Address.Street,
        property.Address.Building,
        listing.Description?.My,
        listing.Description?.En,
        listing.ContactChannels.Select(WireText.Of).ToList(),
        Number: listing.Number);

    internal Task<(IReadOnlyDictionary<DateOnly, int> Published, IReadOnlyDictionary<DateOnly, int> Rented)> CountPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.CountPerDayAsync(start, until, timeZone, ct), cancellationToken);

    /// <summary>Whose removed listing it is; null when it is not removed (any more) or the advertiser deleted it.</summary>
    internal Task<Guid?> FindRemovedAdvertiserAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<Guid?>(async ct =>
            await repository.FindListingAsync(listingId, ct).ConfigureAwait(false) is { State: ListingState.Removed, DeletedAt: null } listing ? listing.AdvertiserId : null, cancellationToken);

    /// <summary>
    /// Takes a removal back after an appeal. True also when the listing is no longer removed (a repeated call); false when
    /// there is nothing to bring back: it is gone, deleted by the advertiser, or one of its rooms no longer exists.
    /// </summary>
    internal Task<bool> RestoreAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindListingAsync(listingId, ct).ConfigureAwait(false) is not { DeletedAt: null } listing
                || await repository.FindPropertyAsync(listing.PropertyId, true, ct).ConfigureAwait(false) is not { } property)
            {
                return false;
            }

            if (listing.State != ListingState.Removed)
            {
                return true;
            }

            if (listing.Offer.RoomIds.Except(property.Rooms.Select(r => r.Id)).Any())
            {
                return false;
            }

            var live = await repository.OtherLiveListingExistsAsync(listing.OfferKey, listing.Id, ct).ConfigureAwait(false);
            listing.RestoreAfterAppeal(live, clock.GetUtcNow());
            return true;
        }, cancellationToken);

    /// <summary>Listings held for review, oldest first (moderation, Phase 13 minimal API).</summary>
    internal Task<IReadOnlyList<ModerationItem>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<ModerationItem>>(async ct =>
        {
            var pending = await repository.ListPendingReviewAsync(Math.Clamp(limit, 1, 200), ct).ConfigureAwait(false);
            return [.. pending.Select(l => new ModerationItem(l.Id, l.Title?.My, l.Title?.En, l.ReviewFlags, l.UpdatedAt))];
        }, cancellationToken);

    internal Task<IReadOnlyList<FoundAd>> SearchAsync(AdSearch search, int limit, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.SearchAsync(search, limit, ct), cancellationToken);

    /// <summary>Whose listing it is, in any state while it is stored; null when it does not exist. For report intake (K-162).</summary>
    public Task<Guid?> AdvertiserOfAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct => (await repository.FindListingAsync(listingId, ct).ConfigureAwait(false))?.AdvertiserId, cancellationToken);

    /// <summary>Any listing in any state, as moderators see it; null when it does not exist.</summary>
    internal Task<ModerationView?> GetForModerationAsync(Guid listingId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await repository.FindListingAsync(listingId, ct).ConfigureAwait(false) is not { } listing)
            {
                return null;
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, false, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            return new ModerationView(ViewOf(listing, property), listing.State, listing.ReviewFlags, listing.AdvertiserId);
        }, cancellationToken);

    private Task<bool> RunAsync(Guid? advertiserId, Guid listingId, bool lockProperty, Func<ListingAggregate, Property, DateTimeOffset, CancellationToken, Task> action, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var listing = await repository.FindListingAsync(listingId, ct).ConfigureAwait(false);
            if (listing is null || (advertiserId is { } owner && listing.AdvertiserId != owner))
            {
                throw NotFound;
            }

            var property = await repository.FindPropertyAsync(listing.PropertyId, lockProperty, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A listing's property is missing.");
            await action(listing, property, clock.GetUtcNow(), ct).ConfigureAwait(false);
            WriteEvents(listing, property);
            return true;
        }, cancellationToken);

    private void WriteEvents(ListingAggregate listing, Property? property)
    {
        foreach (var domainEvent in listing.DomainEvents)
        {
            var needsSnapshot = domainEvent is not (ListingPaused or ListingMarkedRented or ListingExpired or ListingRemoved or ListingHeldForReview or ListingExpiryReminderDue or ListingAvailabilityCheckDue);
            if (needsSnapshot && property is null)
            {
                throw new InvalidOperationException("Snapshot events need the property.");
            }

            repository.AddOutbox(IntegrationEvents.ForListing(listing, property!, domainEvent, CorrelationId));
        }
    }

    private async Task<Property> RequirePropertyAsync(Guid advertiserId, Guid propertyId, bool lockForUpdate, CancellationToken ct)
    {
        var property = await repository.FindPropertyAsync(propertyId, lockForUpdate, ct).ConfigureAwait(false);
        return property is not null && property.AdvertiserId == advertiserId
            ? property
            : throw new ListingDomainException("listing.property_not_found", "Property not found.");
    }

    private async Task<CountryInfo> RequireCountryAsync(string countryCode, CancellationToken ct) =>
        await location.FindCountryAsync(ListingCodes.Country(countryCode), ct).ConfigureAwait(false)
        ?? throw new ListingDomainException("listing.country_not_supported", "The country is not supported.");

    private async Task<OfferTerms> ToTermsAsync(Property property, OfferInput input, IReadOnlyList<int>? existingAmenities, CancellationToken ct)
    {
        var country = await RequireCountryAsync(property.CountryCode, ct).ConfigureAwait(false);
        var price = Price.Create(Money.Create(input.PriceAmount, CheckCurrency(country, input.Currency)), input.PriceBasis, PricePeriod.Monthly);

        if (input.AmenityIds.Count > OfferTerms.MaxAmenities)
        {
            throw new ListingDomainException("listing.amenities_invalid", $"Up to {OfferTerms.MaxAmenities} distinct amenity IDs.");
        }

        // New amenities must be active; ones the listing already has may stay after being retired.
        var active = await reference.ActiveAmenityIdsAsync(ct).ConfigureAwait(false);
        var invalid = input.AmenityIds.Where(id => !active.Contains(id) && existingAmenities?.Contains(id) != true).ToList();
        if (invalid.Count > 0)
        {
            throw new ListingDomainException("listing.amenities_invalid", $"Unknown or retired amenities: {string.Join(", ", invalid)}.");
        }

        return new OfferTerms(input.Arrangement, input.RoomIds, price, input.Deposit, input.AgentFee, input.Utilities, input.Occupancy, input.Lease, input.Rules, input.AmenityIds, input.Floor);
    }

    /// <param name="occupancyPropertyId">The stored property whose other live listings count (K-97: a check of a new listing for a known home); default the listing's property.</param>
    private async Task<ComplianceResult> EvaluateAsync(ListingAggregate listing, Property property, OfferTerms terms, CancellationToken ct, Guid? occupancyPropertyId = null)
    {
        var country = await RequireCountryAsync(property.CountryCode, ct).ConfigureAwait(false);
        var rules = await reference.FindRulesAsync(property, country.Today(clock), ct).ConfigureAwait(false);
        var others = await repository.OtherLiveOccupanciesAsync(occupancyPropertyId ?? property.Id, listing.Id, ct).ConfigureAwait(false);
        return ListingCompliance.Evaluate(property, terms, others, rules);
    }

    private async Task EnsureOfferIsFreeAsync(ListingAggregate listing, CancellationToken ct)
    {
        if (await repository.OtherLiveListingExistsAsync(listing.OfferKey, listing.Id, ct).ConfigureAwait(false))
        {
            throw new ListingDomainException("listing.offer_already_live", "Another live listing already advertises this offer; repost or edit that one instead.");
        }
    }

    private static string CheckCurrency(CountryInfo country, string currency) =>
        string.Equals(ListingCodes.Currency(currency), country.CurrencyCode, StringComparison.Ordinal)
            ? country.CurrencyCode
            : throw new ListingDomainException("listing.currency_invalid", $"Prices in this country are in {country.CurrencyCode}.");

    private static LocalizedText? Title(ListingText text) =>
        text.TitleMy is null && text.TitleEn is null ? null : LocalizedText.Create(text.TitleMy, text.TitleEn, ListingAggregate.MaxTitleLength, "title");

    private static LocalizedText? Description(ListingText text) =>
        text.DescriptionMy is null && text.DescriptionEn is null ? null : LocalizedText.Create(text.DescriptionMy, text.DescriptionEn, ListingAggregate.MaxDescriptionLength, "description");

    private static Task Sync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

/// <summary>
/// Moderator commands (approve, reject, remove, remove one photo), kept apart from <see cref="ListingService"/> so an advertiser-facing
/// endpoint cannot reach a command that skips the ownership check (security review L1). The admin API (Phase 20,
/// ADR-0018) records each decision in the audit log and tells the advertiser.
/// </summary>
public sealed class ListingModerationService(ListingService listings, IAdvertiserDirectory advertisers)
{
    /// <summary>The advertiser's current standing comes from the Profile context (Phase 12).</summary>
    public Task ApproveAsync(Guid listingId, AdvertiserStanding advertiser, CancellationToken cancellationToken) => listings.ApproveAsync(listingId, advertiser, cancellationToken);

    /// <summary>
    /// Approves with the advertiser's standing as Profile knows it now. A moderator may not decide on their own listing
    /// (<c>listing.own_listing</c>).
    /// </summary>
    public async Task ApproveWithCurrentStandingAsync(Guid listingId, Guid moderatorId, CancellationToken cancellationToken)
    {
        var view = await RequireOthersAsync(listingId, moderatorId, cancellationToken).ConfigureAwait(false);
        var standing = await advertisers.GetStandingAsync(view.AdvertiserId, cancellationToken).ConfigureAwait(false)
            ?? throw new ListingDomainException("listing.advertiser_required", "The advertiser no longer has an advertiser profile.");
        await listings.ApproveAsync(listingId, standing, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>First publications and rentals per day, for the statistics page (ADR-0024).</summary>
    public Task<(IReadOnlyDictionary<DateOnly, int> Published, IReadOnlyDictionary<DateOnly, int> Rented)> CountPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken) =>
        listings.CountPerDayAsync(start, until, timeZone, cancellationToken);

    public Task<IReadOnlyList<ModerationItem>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken) => listings.ListPendingReviewAsync(limit, cancellationToken);

    public Task<IReadOnlyList<FoundAd>> SearchAsync(AdSearch search, int limit, CancellationToken cancellationToken) => listings.SearchAsync(search, limit, cancellationToken);

    public Task<ModerationView?> GetAsync(Guid listingId, CancellationToken cancellationToken) => listings.GetForModerationAsync(listingId, cancellationToken);

    public Task RejectAsync(Guid listingId, CancellationToken cancellationToken) => listings.RejectAsync(listingId, cancellationToken);

    /// <summary>Rejects a listing in review; not the moderator's own (<c>listing.own_listing</c>).</summary>
    public async Task RejectAsync(Guid listingId, Guid moderatorId, CancellationToken cancellationToken)
    {
        _ = await RequireOthersAsync(listingId, moderatorId, cancellationToken).ConfigureAwait(false);
        await listings.RejectAsync(listingId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ModerationView> RequireOthersAsync(Guid listingId, Guid moderatorId, CancellationToken cancellationToken)
    {
        var view = await listings.GetForModerationAsync(listingId, cancellationToken).ConfigureAwait(false)
            ?? throw new ListingDomainException("listing.not_found", "Listing not found.");
        return view.AdvertiserId == moderatorId
            ? throw new ListingDomainException("listing.own_listing", "Moderators cannot decide on their own listings.")
            : view;
    }

    public Task RemoveAsync(Guid listingId, string reasonCode, CancellationToken cancellationToken) => listings.RemoveAsync(listingId, reasonCode, cancellationToken);

    /// <summary>Removes an active or paused listing for a reason (Phase 20); not the moderator's own (<c>listing.own_listing</c>).</summary>
    public async Task RemoveAsync(Guid listingId, Guid moderatorId, string reasonCode, CancellationToken cancellationToken)
    {
        _ = await RequireOthersAsync(listingId, moderatorId, cancellationToken).ConfigureAwait(false);
        await listings.RemoveAsync(listingId, reasonCode, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes one photo out of a listing that is live or in review; not the moderator's own (<c>listing.own_listing</c>).</summary>
    public async Task RemovePhotoAsync(Guid listingId, Guid photoId, Guid moderatorId, CancellationToken cancellationToken)
    {
        _ = await RequireOthersAsync(listingId, moderatorId, cancellationToken).ConfigureAwait(false);
        await listings.RemovePhotoAsync(listingId, photoId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whose removed listing it is; null when it is not removed or the advertiser deleted it (ADR-0025).</summary>
    public Task<Guid?> FindRemovedAdvertiserAsync(Guid listingId, CancellationToken cancellationToken) => listings.FindRemovedAdvertiserAsync(listingId, cancellationToken);

    /// <summary>Takes a removal back after an accepted appeal; false when there is nothing to bring back (ADR-0025).</summary>
    public Task<bool> RestoreAsync(Guid listingId, CancellationToken cancellationToken) => listings.RestoreAsync(listingId, cancellationToken);

    public Task<IReadOnlyDictionary<ListingState, int>> CountByStateAsync(Guid advertiserId, CancellationToken cancellationToken) => listings.CountByStateAsync(advertiserId, cancellationToken);
}