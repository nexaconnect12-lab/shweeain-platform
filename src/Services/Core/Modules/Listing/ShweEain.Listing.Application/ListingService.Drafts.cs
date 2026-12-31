using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Application;

/// <summary>A draft as its owner sees it, with the decrypted unit number.</summary>
public sealed record DraftView(Guid Id, int Version, DraftDocument Document, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record DraftSummary(Guid Id, int Version, string? TitleMy, string? TitleEn, int? Step, Guid? CoverPhotoId, DateTimeOffset UpdatedAt);

/// <summary>Something that stops publishing, with the draft field it concerns when there is one.</summary>
public sealed record DraftProblem(string Code, string Message, string? Field = null);

/// <summary>The outcome of checking a draft without publishing it (the wizard's preview step).</summary>
public sealed record DraftCheck(IReadOnlyList<DraftProblem> Problems, IReadOnlyList<ReviewReason> ReviewReasons, bool WillBeReviewed)
{
    public bool CanPublish => Problems.Count == 0;
}

/// <summary>A listing waiting for review, as the moderation list shows it.</summary>
/// <summary>
/// What staff look for among all ads, newest first: a state (none: published, live or paused), words in the title, or
/// the ID of an ad (then in any state) or of an advertiser. <paramref name="Before"/> is the last ID of the previous page.
/// </summary>
public sealed record AdSearch(ListingState? State, string? Text, Guid? Id, Guid? Before);

public sealed record FoundAd(Guid ListingId, string? TitleMy, string? TitleEn, ListingState State, Guid AdvertiserId, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, DateTimeOffset? ExpiresAt);

public sealed record ModerationItem(Guid ListingId, string? TitleMy, string? TitleEn, IReadOnlyList<ReviewReason> ReviewReasons, DateTimeOffset SubmittedAt);

/// <summary>A listing as moderators see it: the public view plus state, review reasons and the advertiser ID.</summary>
public sealed record ModerationView(PublicListingView Listing, ListingState State, IReadOnlyList<ReviewReason> ReviewReasons, Guid AdvertiserId);

public sealed record DraftPublished(Guid ListingId, ListingState State, IReadOnlyList<ReviewReason> ReviewReasons);

/// <summary>Publishing was refused; nothing was saved.</summary>
public sealed class DraftIncompleteException(IReadOnlyList<DraftProblem> problems)
    : Exception("The draft cannot be published: " + string.Join(" ", problems.Select(p => p.Code)))
{
    public IReadOnlyList<DraftProblem> Problems { get; } = problems;
}

/// <summary>
/// Wizard drafts (FR-LST-01, FR-LST-02, FR-LST-06; Phase 13). A draft is a document the advertiser saves as often as
/// they like; publishing turns it into a property and a listing in one transaction, runs every check the domain runs
/// (INV-01, INV-06, INV-07, INV-09, INV-11) and the review screen, and deletes the draft.
/// </summary>
public sealed partial class ListingService
{
    private static readonly HashSet<ReviewReason> RiskReasons =
    [
        ReviewReason.ContactDetailsInText, ReviewReason.LinkInText, ReviewReason.UnitNumberInText, ReviewReason.PossibleDuplicate, ReviewReason.FirstListing,
        ReviewReason.OffensiveWordInText,
    ];

    private HashSet<ReviewReason> ScanText(DraftText? text)
    {
        string?[] texts = [text?.TitleMy, text?.TitleEn, text?.DescriptionMy, text?.DescriptionEn];
        var reasons = new HashSet<ReviewReason>(ListingContentScreen.Scan(texts));
        if (screen.IsOffensive(texts))
        {
            reasons.Add(ReviewReason.OffensiveWordInText);
        }

        return reasons;
    }

    public Task<IReadOnlyList<DraftSummary>> ListDraftsAsync(Guid advertiserId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync<IReadOnlyList<DraftSummary>>(async ct =>
        {
            var drafts = await repository.ListDraftsAsync(advertiserId, ct).ConfigureAwait(false);
            return [.. drafts.Select(d =>
            {
                var doc = DraftDocuments.Restore(d.Data);
                return new DraftSummary(d.Id, d.Version, doc.Text?.TitleMy, doc.Text?.TitleEn, doc.Step, d.PhotoIds.Length > 0 ? d.PhotoIds[0] : null, d.UpdatedAt);
            })];
        }, cancellationToken);

    /// <summary>Null when the draft does not exist or belongs to someone else.</summary>
    public Task<DraftView?> GetDraftAsync(Guid advertiserId, Guid draftId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
            await FindOwnDraftAsync(advertiserId, draftId, ct).ConfigureAwait(false) is { } draft ? View(draft) : null, cancellationToken);

    /// <summary>Starts a draft. Only advertisers (Phase 12 profile) may, up to <see cref="ListingOptions.MaxDrafts"/>.</summary>
    public async Task<DraftView> CreateDraftDocumentAsync(Guid advertiserId, DraftDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        _ = await advertisers.GetStandingAsync(advertiserId, cancellationToken).ConfigureAwait(false)
            ?? throw new ListingDomainException("listing.advertiser_required", "Set up an advertiser profile first.");
        return await unitOfWork.ExecuteAsync(async ct =>
        {
            // K-103: parallel creates must not both pass the count.
            await repository.LockAdvertiserAsync(advertiserId, ct).ConfigureAwait(false);
            if (await repository.CountDraftsAsync(advertiserId, ct).ConfigureAwait(false) >= options.MaxDrafts)
            {
                throw new ListingDomainException("listing.draft_limit", $"Up to {options.MaxDrafts} drafts; publish or delete one first.");
            }

            var now = clock.GetUtcNow();
            var draft = ListingDraft.Create(Guid.CreateVersion7(now), advertiserId, now);
            await StoreAsync(draft, document, now, ct).ConfigureAwait(false);
            repository.Add(draft);
            return View(draft, document.UnitNumber);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Replaces the document. <paramref name="expectedVersion"/> must be the version the client last saw.</summary>
    public Task<DraftView> SaveDraftAsync(Guid advertiserId, Guid draftId, int expectedVersion, DraftDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return unitOfWork.ExecuteAsync(async ct =>
        {
            var draft = await RequireOwnDraftAsync(advertiserId, draftId, expectedVersion, ct).ConfigureAwait(false);
            await StoreAsync(draft, document, clock.GetUtcNow(), ct).ConfigureAwait(false);
            return View(draft, document.UnitNumber);
        }, cancellationToken);
    }

    public Task<bool> DeleteDraftDocumentAsync(Guid advertiserId, Guid draftId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            if (await FindOwnDraftAsync(advertiserId, draftId, ct).ConfigureAwait(false) is not { } draft)
            {
                return false;
            }

            repository.Remove(draft);
            return true;
        }, cancellationToken);

    /// <summary>Runs every publish check on the draft without saving anything (the preview step).</summary>
    public Task<DraftCheck> CheckDraftAsync(Guid advertiserId, Guid draftId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            var draft = await FindOwnDraftAsync(advertiserId, draftId, ct).ConfigureAwait(false) ?? throw DraftNotFound;
            var built = await BuildAsync(draft, forPublish: false, ct).ConfigureAwait(false);
            return new DraftCheck(built.Problems, built.Reasons, built.Problems.Count == 0 && built.RequiresReview);
        }, cancellationToken);

    /// <summary>
    /// Publishes the draft: Active, or PendingReview when the review mode asks for it. Throws
    /// <see cref="DraftIncompleteException"/> with every problem when it cannot be published.
    /// </summary>
    public Task<DraftPublished> PublishDraftAsync(Guid advertiserId, Guid draftId, int expectedVersion, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(async ct =>
        {
            // Two publishes of one advertiser at once must not both create a property for the same home (K-97, K-103).
            await repository.LockAdvertiserAsync(advertiserId, ct).ConfigureAwait(false);
            var draft = await RequireOwnDraftAsync(advertiserId, draftId, expectedVersion, ct).ConfigureAwait(false);
            var built = await BuildAsync(draft, forPublish: true, ct).ConfigureAwait(false);
            if (built.Problems.Count > 0 || built.Listing is null || built.Property is null)
            {
                throw new DraftIncompleteException(built.Problems);
            }

            if (built.NewProperty)
            {
                repository.Add(built.Property);
            }

            repository.Add(built.Listing);
            WriteEvents(built.Listing, built.Property);
            repository.Remove(draft);
            return new DraftPublished(built.Listing.Id, built.Listing.State, built.Reasons);
        }, cancellationToken);

    /// <summary>Deletes drafts not saved for <see cref="ListingOptions.DraftRetentionDays"/> days.</summary>
    public Task<int> PurgeStaleDraftsAsync(CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.DeleteDraftsSavedBeforeAsync(clock.GetUtcNow() - TimeSpan.FromDays(options.DraftRetentionDays), ct), cancellationToken);

    /// <summary>For the Media module: whether anyone may see the photo (it is on an active, unexpired listing).</summary>
    public Task<bool> IsPhotoPublicAsync(Guid photoId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.PhotoIsPublicAsync(photoId, clock.GetUtcNow(), ct), cancellationToken);

    /// <summary>For the Media module: whether a listing waiting for review shows the photo (moderators may see it).</summary>
    public Task<bool> IsPhotoUnderReviewAsync(Guid photoId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(ct => repository.PhotoIsUnderReviewAsync(photoId, ct), cancellationToken);

    /// <summary>Whether the user has an advertiser profile (photo uploads need one, like drafts).</summary>
    public async Task<bool> IsAdvertiserAsync(Guid userId, CancellationToken cancellationToken) =>
        await advertisers.GetStandingAsync(userId, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>For the Media module's clean-up: which photos a listing or draft still uses.</summary>
    /// <remarks>Photos of a closed listing count as used while a report case holds it: they are evidence.</remarks>
    public async Task<IReadOnlySet<Guid>> PhotosInUseAsync(IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken)
    {
        var (used, closed) = await unitOfWork.ExecuteAsync(
            async ct => (await repository.PhotosInUseAsync(photoIds, ct).ConfigureAwait(false), await repository.ClosedListingsWithPhotosAsync(photoIds, ct).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        if (closed.Count == 0)
        {
            return used;
        }

        var held = await holds.HeldAsync([.. closed.Select(l => l.ListingId)], cancellationToken).ConfigureAwait(false);
        var asked = photoIds.ToHashSet();
        return used.Concat(closed.Where(l => held.Contains(l.ListingId)).SelectMany(l => l.PhotoIds).Where(asked.Contains)).ToHashSet();
    }

    private static ListingDomainException DraftNotFound => new("listing.draft_not_found", "Draft not found.");

    private async Task<ListingDraft?> FindOwnDraftAsync(Guid advertiserId, Guid draftId, CancellationToken ct) =>
        await repository.FindDraftAsync(draftId, ct).ConfigureAwait(false) is { } draft && draft.AdvertiserId == advertiserId ? draft : null;

    private async Task<ListingDraft> RequireOwnDraftAsync(Guid advertiserId, Guid draftId, int expectedVersion, CancellationToken ct)
    {
        var draft = await FindOwnDraftAsync(advertiserId, draftId, ct).ConfigureAwait(false) ?? throw DraftNotFound;
        return draft.Version == expectedVersion
            ? draft
            : throw new ListingDomainException("listing.draft_version_conflict", $"The draft was saved elsewhere (now version {draft.Version}); reload it.");
    }

    private async Task StoreAsync(ListingDraft draft, DraftDocument document, DateTimeOffset now, CancellationToken ct)
    {
        var unit = DraftDocuments.NormaliseUnitNumber(document.UnitNumber);
        var protectedUnit = unit is null ? null : unitNumbers.Protect(unit);

        // A stored unit number that cannot be decrypted (lost key ring) reaches the client as empty: keep it rather than
        // erase it with the next autosave (T-60).
        if (unit is null && draft.UnitNumberProtected is { } stored && unitNumbers.Unprotect(stored) is null)
        {
            protectedUnit = stored;
        }

        // The document keeps what the user sent, so the check can name a photo that is not theirs, but only their own
        // photos count as used: nobody can keep someone else's photo from being deleted (T-62).
        var requested = document.PhotoIds ?? [];
        var own = requested.Count == 0
            ? []
            : (await media.FindOwnPhotosAsync(draft.AdvertiserId, requested, ct).ConfigureAwait(false)).Select(p => p.Id).ToHashSet();
        draft.Save(DraftDocuments.Serialize(document), protectedUnit, [.. requested.Where(own.Contains)], now);
    }

    private DraftView View(ListingDraft draft, string? knownUnitNumber = null)
    {
        var unit = knownUnitNumber is not null
            ? DraftDocuments.NormaliseUnitNumber(knownUnitNumber)
            : draft.UnitNumberProtected is { } stored ? unitNumbers.Unprotect(stored) : null;
        return new DraftView(draft.Id, draft.Version, DraftDocuments.Restore(draft.Data) with { UnitNumber = unit }, draft.CreatedAt, draft.UpdatedAt);
    }

    private sealed record Built(IReadOnlyList<DraftProblem> Problems, IReadOnlyList<ReviewReason> Reasons, bool RequiresReview, Property? Property, ListingAggregate? Listing, bool NewProperty = true);

    /// <summary>
    /// Builds the property and listing in memory and runs the publish decision on them. Nothing is added to the unit of
    /// work here, so a check leaves no trace; publish adds the results. When the advertiser already has the same home
    /// (K-97: same postal code, unit number and property details), its occupancy counts the other live listings of that
    /// home; on publish the new rooms are added to that property (locked) instead of creating another one.
    /// </summary>
    private async Task<Built> BuildAsync(ListingDraft draft, bool forPublish, CancellationToken ct)
    {
        var doc = DraftDocuments.Restore(draft.Data);
        var problems = new List<DraftProblem>();
        Missing(doc, problems);
        if (problems.Count > 0)
        {
            return new Built(problems, [], false, null, null);
        }

        var now = clock.GetUtcNow();
        Property property;
        Property? sameHome;
        ListingAggregate listing;
        OfferTerms terms;
        try
        {
            var country = await RequireCountryAsync(doc.CountryCode!, ct).ConfigureAwait(false);
            var postal = await location.FindPostalAddressAsync(country.Code, doc.PostalCode!, ct).ConfigureAwait(false);
            if (postal is null)
            {
                return new Built([new DraftProblem("listing.postal_code_not_found", "The postal code was not found.", "postalCode")], [], false, null, null);
            }

            var p = doc.Property!;
            var hdb = p.PropertyType == PropertyType.Hdb;
            var details = new PropertyDetails(
                p.PropertyType!.Value,
                hdb ? p.FlatType is null or FlatType.NotApplicable ? FlatType.Unknown : p.FlatType.Value : FlatType.NotApplicable,
                Known.From(p.FloorAreaSqm),
                p.OwnerStaying ?? YesNoUnknown.Unknown,
                Known.From(p.OtherOccupants));
            sameHome = await FindSameHomeAsync(draft, country.Code, postal.PostalCode, details, ct).ConfigureAwait(false);
            if (forPublish && sameHome is not null)
            {
                property = await repository.FindPropertyAsync(sameHome.Id, true, ct).ConfigureAwait(false) ?? sameHome;
            }
            else
            {
                property = Property.Create(
                    Guid.CreateVersion7(now),
                    draft.AdvertiserId,
                    country.Code,
                    details,
                    PropertyAddress.Create(postal.PostalCode, postal.Block, postal.Street, postal.Building),
                    GeoPoint.Create(postal.Latitude, postal.Longitude),
                    now);
                property.SetUnitNumber(draft.UnitNumberProtected, now);
            }
            // At a home the advertiser already lists, each room of the draft is matched, in order, to an existing room with
            // the same details, and only rooms not there yet are added. The same room then keeps its ID, so a second ad for
            // it has the same offer key and is refused while the first is live (INV-02), and the home does not fill up with
            // copies (code review H2).
            var unmatched = forPublish && sameHome is not null ? property.Rooms.OrderBy(r => r.Id).ToList() : [];
            var roomIds = doc.Rooms!.Select(r =>
            {
                var roomDetails = new RoomDetails(
                    r.RoomType!.Value, r.BathroomType ?? BathroomType.Unknown, r.BedType ?? BedType.Unknown, r.Furnishing ?? Furnishing.Unknown, Known.From(r.MaxOccupancy));
                var existing = unmatched.FirstOrDefault(e => e.RoomType == roomDetails.RoomType && e.BathroomType == roomDetails.BathroomType
                    && e.BedType == roomDetails.BedType && e.Furnishing == roomDetails.Furnishing && e.MaxOccupancy == roomDetails.MaxOccupancy);
                if (existing is not null)
                {
                    unmatched.Remove(existing);
                    return existing.Id;
                }

                return property.AddRoom(Guid.CreateVersion7(now), roomDetails, now).Id;
            }).ToList();

            var o = doc.Offer!;
            var offerRooms = o.RoomIndexes is { Count: > 0 } indexes ? [.. indexes.Select(i => roomIds[i])]
                : o.Arrangement == Arrangement.EntireProperty ? roomIds
                : [];
            var input = new OfferInput(
                o.Arrangement!.Value,
                offerRooms,
                o.PriceAmount!.Value,
                country.CurrencyCode,
                o.PriceBasis!.Value,
                new DepositTerms(o.Deposit?.Status ?? TermsStatus.Unknown, o.Deposit?.Amount, o.Deposit?.Months),
                new AgentFeeTerms(o.AgentFee?.Status ?? TermsStatus.Unknown, o.AgentFee?.Amount),
                new UtilitiesTerms(o.Utilities?.Status ?? UtilitiesStatus.Unknown, o.Utilities?.Amount),
                new Occupancy(Known.From(o.MaxOccupancy), Known.From(o.CurrentOccupants)),
                new LeaseTerms(o.AvailableFrom!.Value, Known.From(o.MinLeaseMonths), Known.From(o.MaxLeaseMonths)),
                new HouseRules(o.Cooking ?? CookingPolicy.Unknown, o.Smoking ?? HouseRulePolicy.Unknown, o.Visitors ?? HouseRulePolicy.Unknown, o.Pets ?? HouseRulePolicy.Unknown, o.ForGender ?? OfferGender.Unknown),
                o.AmenityIds ?? []);
            terms = await ToTermsAsync(property, input, null, ct).ConfigureAwait(false);
            listing = ListingAggregate.CreateDraft(Guid.CreateVersion7(now), property, terms, now);
            var text = doc.Text!;
            listing.SetText(Title(new ListingText(text.TitleMy, text.TitleEn, null, null)), Description(new ListingText(null, null, text.DescriptionMy, text.DescriptionEn)), now);
            listing.SetContactChannels(doc.ContactChannels ?? [], now);
        }
        catch (ListingDomainException ex)
        {
            return new Built([.. Problems(ex)], [], false, null, null);
        }

        var reasons = ScanText(doc.Text);

        var photoIds = doc.PhotoIds ?? [];
        if (photoIds.Count > options.MaxPhotos)
        {
            problems.Add(new DraftProblem("listing.photos_invalid", $"Up to {options.MaxPhotos} photos.", "photoIds"));
        }
        else if (photoIds.Count > 0)
        {
            var found = await media.FindOwnPhotosAsync(draft.AdvertiserId, photoIds, ct).ConfigureAwait(false);
            var known = found.Select(f => f.Id).ToHashSet();
            if (photoIds.Any(id => !known.Contains(id)))
            {
                problems.Add(new DraftProblem("listing.photo_not_found", "A photo was deleted or is not yours; remove it and save again.", "photoIds"));
            }
            else
            {
                listing.SetPhotos(photoIds, now);
                if (await media.UploadedByOthersAsync(draft.AdvertiserId, [.. found.Select(f => f.ContentHash)], ct).ConfigureAwait(false))
                {
                    reasons.Add(ReviewReason.PossibleDuplicate);
                }
            }
        }

        if (await repository.SimilarLiveListingOfOthersExistsAsync(draft.AdvertiserId, property.CountryCode, property.Address.PostalCode, terms.Arrangement, terms.Price.Money.Amount, ct).ConfigureAwait(false))
        {
            reasons.Add(ReviewReason.PossibleDuplicate);
        }

        if (!await repository.HasPublishedAsync(draft.AdvertiserId, ct).ConfigureAwait(false))
        {
            reasons.Add(ReviewReason.FirstListing);
        }

        if (options.ReviewMode == ListingReviewMode.All)
        {
            reasons.Add(ReviewReason.ReviewAll);
        }

        var requiresReview = options.ReviewMode switch
        {
            ListingReviewMode.All => true,
            ListingReviewMode.None => false,
            _ => reasons.Any(r => RiskReasons.Contains(r) && (r != ReviewReason.FirstListing || options.ReviewFirstListing)),
        };

        var standing = await advertisers.GetStandingAsync(draft.AdvertiserId, ct).ConfigureAwait(false);
        if (standing is null)
        {
            problems.Add(new DraftProblem("listing.advertiser_required", "Set up an advertiser profile first."));
        }

        if (problems.Count > 0)
        {
            return new Built(problems, [.. reasons.Order()], requiresReview, null, null);
        }

        try
        {
            var compliance = await EvaluateAsync(listing, property, terms, ct, sameHome?.Id).ConfigureAwait(false);
            var flagged = new ComplianceResult(compliance.Violations, compliance.Flags.Union(reasons).ToHashSet());
            listing.Submit(property, new PublishContext(now, standing!, options.ToSettings(), flagged, requiresReview));
        }
        catch (ListingDomainException ex)
        {
            return new Built([.. Problems(ex)], [.. reasons.Order()], requiresReview, null, null);
        }

        return new Built([], [.. listing.ReviewFlags], requiresReview, property, listing, !forPublish || sameHome is null);
    }

    /// <summary>
    /// K-97: the advertiser's existing property for the same home: same postal code, same unit number (both compared
    /// decrypted; none on both sides also matches) and the same property details. A home whose details changed is a new
    /// property, so a published listing's snapshot never changes under it without an event.
    /// </summary>
    private async Task<Property?> FindSameHomeAsync(ListingDraft draft, string countryCode, string postalCode, PropertyDetails details, CancellationToken ct)
    {
        var candidates = await repository.FindOwnPropertiesAtAsync(draft.AdvertiserId, countryCode, postalCode, ct).ConfigureAwait(false);
        if (candidates.Count == 0)
        {
            return null;
        }

        var unit = draft.UnitNumberProtected is { } u ? unitNumbers.Unprotect(u) : null;
        if (draft.UnitNumberProtected is not null && unit is null)
        {
            return null; // Cannot tell which home it is.
        }

        foreach (var candidate in candidates)
        {
            var same = new PropertyDetails(candidate.PropertyType, candidate.FlatType, candidate.FloorAreaSqm, candidate.OwnerStaying, candidate.OtherOccupants) == details;
            var candidateUnit = candidate.UnitNumberProtected is { } c ? unitNumbers.Unprotect(c) : null;
            if (same && (candidate.UnitNumberProtected is null) == (unit is null) && string.Equals(candidateUnit, unit, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<DraftProblem> Problems(ListingDomainException ex) =>
        ex.Violations.Count > 0 ? ex.Violations.Select(v => new DraftProblem(v.Code, v.Message)) : [new DraftProblem(ex.Code, ex.Message, ex.Code == "listing.amenities_invalid" ? "offer.amenityIds" : null)];

    /// <summary>INV-01 and the wizard's own requirements, reported per field.</summary>
    private static void Missing(DraftDocument d, List<DraftProblem> problems)
    {
        void Require(bool present, string field, string message)
        {
            if (!present)
            {
                problems.Add(new DraftProblem("listing.field_required", message, field));
            }
        }

        Require(d.CountryCode is not null, "countryCode", "Choose the country.");
        Require(d.PostalCode is not null, "postalCode", "Enter the postal code.");
        Require(d.Property?.PropertyType is not null, "property.propertyType", "Choose the property type.");
        Require(d.Rooms is { Count: > 0 }, "rooms", "Add at least one room.");
        for (var i = 0; i < (d.Rooms?.Count ?? 0); i++)
        {
            Require(d.Rooms![i].RoomType is not null, $"rooms[{i}].roomType", "Choose the room type.");
        }

        Require(d.Offer?.Arrangement is not null, "offer.arrangement", "Choose what you are renting out.");
        Require(d.Offer?.Arrangement == Arrangement.EntireProperty || d.Offer?.RoomIndexes is { Count: > 0 }, "offer.roomIndexes", "Choose the rooms of this offer.");
        Require(d.Offer?.PriceAmount is not null, "offer.priceAmount", "Enter the monthly rent.");
        Require(d.Offer?.PriceBasis is not null, "offer.priceBasis", "Say what the rent covers (per person, room, bed or whole home).");
        Require(d.Offer?.AvailableFrom is not null, "offer.availableFrom", "Enter the date it is available from.");
        Require(!string.IsNullOrWhiteSpace(d.Text?.TitleMy) || !string.IsNullOrWhiteSpace(d.Text?.TitleEn), "text", "Add a title in Myanmar or English.");
    }
}
