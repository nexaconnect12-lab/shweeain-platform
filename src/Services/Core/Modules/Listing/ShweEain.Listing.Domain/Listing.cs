namespace ShweEain.Listing.Domain;

public enum ListingState
{
    Draft = 0,
    PendingReview = 1,
    Active = 2,
    Paused = 3,
    Rented = 4,
    Expired = 5,
    Archived = 6,
    Rejected = 7,
    Removed = 8,
}

/// <summary>How tenants may contact the advertiser. The details live in the Profile context (Phase 12).</summary>
public enum ContactChannel
{
    InAppChat = 0,
    Phone = 1,
    Whatsapp = 2,
    Telegram = 3,
    Viber = 4,
}

public enum PublicationKind
{
    Published = 0,
    Resumed = 1,
    Reposted = 2,

    /// <summary>Back to Active after an edit was reviewed or a rejected listing resubmitted, keeping the expiry date (Phase 14).</summary>
    Reinstated = 3,
}

/// <summary>What happened to a listing, for its history (FR-LST-10, Phase 14).</summary>
public enum ListingAction
{
    Submitted = 0,
    Approved = 1,
    Rejected = 2,
    Edited = 3,
    HeldForReview = 4,
    Resubmitted = 5,
    Paused = 6,
    Resumed = 7,
    MarkedRented = 8,
    Expired = 9,
    Reposted = 10,
    AvailabilityConfirmed = 11,
    Archived = 12,
    Removed = 13,
    Deleted = 14,

    /// <summary>A removal was taken back after an appeal (ADR-0025).</summary>
    Restored = 15,

    /// <summary>Paused by the system: the advertiser did not say whether the room is still available.</summary>
    PausedWithoutAnswer = 16,
}

/// <summary>What an advertiser may do with a listing now (My Ads, Phase 14), as the app offers it.</summary>
public enum ListingCommand
{
    Edit = 0,
    Pause = 1,
    Resume = 2,
    MarkRented = 3,
    ConfirmAvailability = 4,
    Repost = 5,
    Archive = 6,
    Delete = 7,
    Resubmit = 8,
}

/// <summary>
/// One step in a listing's life as its advertiser sees it (FR-LST-10): what happened, the state after it and, for an
/// edit, which parts changed (codes such as <c>text</c>, <c>photos</c>, <c>price</c>; never the texts themselves). The
/// price after a price change or repost is kept, because the advertiser sees their own price history.
/// </summary>
public sealed class ListingHistoryEntry
{
    private ListingHistoryEntry()
    {
    }

    public Guid Id { get; private set; }

    public Guid ListingId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public ListingAction Action { get; private set; }

    public ListingState StateAfter { get; private set; }

    public string[] Changes { get; private set; } = [];

    public decimal? PriceAmount { get; private set; }

    internal static ListingHistoryEntry Create(Guid listingId, ListingAction action, ListingState stateAfter, DateTimeOffset at, string[]? changes, decimal? priceAmount) =>
        new()
        {
            Id = Guid.CreateVersion7(at),
            ListingId = listingId,
            At = at,
            Action = action,
            StateAfter = stateAfter,
            Changes = changes ?? [],
            PriceAmount = priceAmount,
        };
}

/// <summary>The parts of a listing an edit changed (history codes; also what decides whether the edit is screened).</summary>
public static class ListingChange
{
    public const string Text = "text";
    public const string Photos = "photos";

    /// <summary>A moderator took one photo out; the advertiser changed nothing.</summary>
    public const string PhotoRemovedByModerator = "photo_removed";
    public const string Contact = "contact";
    public const string Price = "price";
    public const string Availability = "availability";
    public const string Details = "details";
}

/// <summary>One entry into the Active state (FR-LST-10 history).</summary>
public sealed class ListingPublication
{
    private ListingPublication()
    {
    }

    public Guid Id { get; private set; }

    public Guid ListingId { get; private set; }

    public PublicationKind Kind { get; private set; }

    public DateTimeOffset At { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    internal static ListingPublication Create(Guid listingId, PublicationKind kind, DateTimeOffset at, DateTimeOffset? expiresAt) =>
        new() { Id = Guid.CreateVersion7(at), ListingId = listingId, Kind = kind, At = at, ExpiresAt = expiresAt };
}

/// <summary>A repost with the price and availability the advertiser confirmed (INV-03).</summary>
public sealed class ListingRepost
{
    private ListingRepost()
    {
        Currency = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ListingId { get; private set; }

    public DateTimeOffset RepostedAt { get; private set; }

    public ListingState FromState { get; private set; }

    public decimal PriceAmount { get; private set; }

    public string Currency { get; private set; }

    public PriceBasis PriceBasis { get; private set; }

    public DateOnly AvailableFrom { get; private set; }

    internal static ListingRepost Create(Guid listingId, ListingState from, RepostConfirmation confirmation, DateTimeOffset at) =>
        new()
        {
            Id = Guid.CreateVersion7(at),
            ListingId = listingId,
            RepostedAt = at,
            FromState = from,
            PriceAmount = confirmation.Price.Money.Amount,
            Currency = confirmation.Price.Money.Currency,
            PriceBasis = confirmation.Price.Basis,
            AvailableFrom = confirmation.AvailableFrom,
        };
}

/// <summary>
/// Aggregate root: an advertisement for one rental offer, with its lifecycle (DOMAIN_MODEL.md §1, state machine and
/// INV-01…11). Holds the property and rooms by ID; commands that need them receive the loaded property.
/// </summary>
public sealed class Listing : AggregateRoot
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 4000;

    /// <summary>Upper bound for photos per listing; the configured limit (<c>Listing:MaxPhotos</c>) may be lower.</summary>
    public const int MaxPhotos = 30;

    /// <summary>States in which a listing counts as live for its offer (INV-02) and for occupancy (INV-06).</summary>
    public static readonly IReadOnlySet<ListingState> LiveStates = new HashSet<ListingState> { ListingState.PendingReview, ListingState.Active, ListingState.Paused };

    /// <summary>
    /// Review reasons that hold a listing for a moderator (content and duplicates, or every change under review mode
    /// All); the compliance notes do not. Kept on a hidden listing that was edited, they send its repost or resubmission
    /// to review (Phase 14 security review H1, L3).
    /// </summary>
    public static readonly IReadOnlySet<ReviewReason> HoldReasons = new HashSet<ReviewReason>
    {
        ReviewReason.ContactDetailsInText, ReviewReason.LinkInText, ReviewReason.UnitNumberInText, ReviewReason.PossibleDuplicate, ReviewReason.ReviewAll,
        ReviewReason.OffensiveWordInText, ReviewReason.NameInText,
    };

    private readonly List<ListingPublication> _publications = [];
    private readonly List<ListingRepost> _reposts = [];
    private readonly List<ListingHistoryEntry> _history = [];
    private List<ContactChannel> _contactChannels = [];
    private List<ReviewReason> _reviewFlags = [];
    private List<Guid> _photoIds = [];

    /// <summary>The number people name the ad by, for example to support. Given by the database when it is first saved.</summary>
    public long Number { get; private set; }

    private Listing()
    {
        CountryCode = string.Empty;
        OfferKey = string.Empty;
        Offer = null!;
    }

    public Guid Id { get; private set; }

    public Guid PropertyId { get; private set; }

    public Guid AdvertiserId { get; private set; }

    public string CountryCode { get; private set; }

    /// <summary>INV-02 offer identity (see <see cref="OfferTerms.OfferKey"/>).</summary>
    public string OfferKey { get; private set; }

    public ListingState State { get; private set; }

    public LocalizedText? Title => LocalizedText.Restore(TitleMy, TitleEn);

    public LocalizedText? Description => LocalizedText.Restore(DescriptionMy, DescriptionEn);

    public RentalOffer Offer { get; private set; }

    public IReadOnlyList<ContactChannel> ContactChannels => _contactChannels;

    public IReadOnlyList<ReviewReason> ReviewFlags => _reviewFlags;

    /// <summary>Photo IDs of the Media context in display order; the first is the cover (FR-LST-04).</summary>
    public IReadOnlyList<Guid> PhotoIds => _photoIds;

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? RepostedAt { get; private set; }

    public int RepostCount { get; private set; }

    public DateTimeOffset? AvailabilityConfirmedAt { get; private set; }

    public string? RemovalReason { get; private set; }

    public IReadOnlyList<ListingPublication> Publications => _publications;

    public IReadOnlyList<ListingRepost> Reposts => _reposts;

    /// <summary>
    /// History entries added since the listing was loaded (append-only; the full history is read with its own query, like
    /// <see cref="Publications"/> and <see cref="Reposts"/>).
    /// </summary>
    public IReadOnlyList<ListingHistoryEntry> History => _history;

    /// <summary>When the advertiser deleted the listing from My Ads (it stays stored, Archived, per the retention policy).</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Set when the owner's account was deleted while a report case held the ad: it is erased with the case, without waiting (ADR-0019).</summary>
    public DateTimeOffset? OwnerDeletedAt { get; private set; }

    /// <summary>When the expiry reminder for the current validity was raised; cleared by every publication.</summary>
    public DateTimeOffset? ExpiryReminderAt { get; private set; }

    /// <summary>
    /// When the advertiser was asked whether the room is still available and has not answered yet; also kept while the ad is
    /// paused for that reason (<see cref="PausedWithoutAnswer"/>).
    /// </summary>
    public DateTimeOffset? AvailabilityAskedAt { get; private set; }

    /// <summary>Paused by the system because the question whether the room is still available was not answered.</summary>
    public bool PausedWithoutAnswer => State == ListingState.Paused && AvailabilityAskedAt is not null;

    public bool IsLive => LiveStates.Contains(State);

    internal string? TitleMy { get; private set; }

    internal string? TitleEn { get; private set; }

    internal string? DescriptionMy { get; private set; }

    internal string? DescriptionEn { get; private set; }

    /// <summary>Starts a draft for an offer in a property the advertiser owns.</summary>
    public static Listing CreateDraft(Guid id, Property property, OfferTerms terms, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(terms);
        if (id == Guid.Empty)
        {
            throw new ListingDomainException("listing.id_required", "A listing ID is required.");
        }

        terms.Validate(property);
        var listing = new Listing
        {
            Id = id,
            PropertyId = property.Id,
            AdvertiserId = property.AdvertiserId,
            CountryCode = property.CountryCode,
            State = ListingState.Draft,
            OfferKey = OfferTerms.OfferKey(property.Id, terms.RoomIds, terms.Arrangement),
            Offer = RentalOffer.Create(id, terms),
        };
        listing.Created(now);
        return listing;
    }

    /// <summary>Title and description (optional until the wizard generates them, Phase 13). Returns <c>true</c> if changed.</summary>
    public bool SetText(LocalizedText? title, LocalizedText? description, DateTimeOffset now)
    {
        EnsureNotFinal();
        if (Equals(Title, title) && Equals(Description, description))
        {
            return false;
        }

        (TitleMy, TitleEn) = (title?.My, title?.En);
        (DescriptionMy, DescriptionEn) = (description?.My, description?.En);
        Edited(now, () => new ListingUpdated(Id, now));
        return true;
    }

    /// <summary>
    /// How tenants may reach the advertiser. The chat in the app is always one of them: other contacts are shown only once
    /// confirmed, so an ad without the chat could be impossible to answer (K-211).
    /// </summary>
    public bool SetContactChannels(IReadOnlyCollection<ContactChannel> channels, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(channels);
        EnsureNotFinal();
        if (channels.Any(c => !Enum.IsDefined(c)))
        {
            throw new ListingDomainException("listing.contact_channel_invalid", "Unknown contact channel.");
        }

        var ordered = channels.Append(ContactChannel.InAppChat).Distinct().Order().ToList();
        if (ordered.SequenceEqual(_contactChannels))
        {
            return false;
        }

        _contactChannels = ordered;
        Edited(now, () => new ListingUpdated(Id, now));
        return true;
    }

    /// <summary>Sets the photos in display order (the first is the cover). Returns <c>true</c> if changed.</summary>
    public bool SetPhotos(IReadOnlyList<Guid> photoIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(photoIds);
        EnsureNotFinal();
        if (photoIds.Count > MaxPhotos || photoIds.Distinct().Count() != photoIds.Count || photoIds.Contains(Guid.Empty))
        {
            throw new ListingDomainException("listing.photos_invalid", $"Up to {MaxPhotos} distinct photos.");
        }

        if (photoIds.SequenceEqual(_photoIds))
        {
            return false;
        }

        _photoIds = [.. photoIds];
        Edited(now, () => new ListingUpdated(Id, now));
        return true;
    }

    /// <summary>
    /// Changes the offer. Drafts and rejected listings change freely. A live listing keeps its rooms and arrangement
    /// (its offer identity, INV-02), must pass the compliance checks again, and raises the event matching what changed
    /// (INV-08).
    /// </summary>
    /// <returns>The parts that changed (<see cref="ListingChange"/> codes); empty when nothing did.</returns>
    public IReadOnlyList<string> ChangeOffer(Property property, OfferTerms terms, ComplianceResult? compliance, DateTimeOffset now, ListingLifecycleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(settings);
        EnsureNotFinal();
        EnsureProperty(property);
        terms.Validate(property);

        var before = Offer.ToTerms();
        var priceChanged = before.Price != terms.Price || before.Deposit != terms.Deposit || before.AgentFee != terms.AgentFee || before.Utilities != terms.Utilities;
        var availabilityChanged = before.Lease != terms.Lease || before.Occupancy != terms.Occupancy;
        var otherChanged = before.Rules != terms.Rules || before.Floor != terms.Floor || !before.AmenityIds.Order().SequenceEqual(terms.AmenityIds.Order())
            || before.Arrangement != terms.Arrangement || !before.RoomIds.Order().SequenceEqual(terms.RoomIds.Order());
        List<string> changes = [];
        if (priceChanged)
        {
            changes.Add(ListingChange.Price);
        }

        if (availabilityChanged)
        {
            changes.Add(ListingChange.Availability);
        }

        if (otherChanged)
        {
            changes.Add(ListingChange.Details);
        }

        // Expired and rented listings are hidden too: their advertiser may correct them before reposting.
        if (State is ListingState.Draft or ListingState.Rejected or ListingState.Expired or ListingState.Rented)
        {
            if (State is ListingState.Expired or ListingState.Rented)
            {
                EnsureSameOffer(before, terms);
            }

            if (changes.Count == 0)
            {
                return changes;
            }

            OfferKey = OfferTerms.OfferKey(property.Id, terms.RoomIds, terms.Arrangement);
            Offer.Apply(terms);
            Changed(now);
            return changes;
        }

        if (State is not (ListingState.Active or ListingState.Paused or ListingState.PendingReview))
        {
            throw InvalidTransition("change the offer of");
        }

        EnsureSameOffer(before, terms);
        if (compliance is null)
        {
            throw new ArgumentNullException(nameof(compliance), "Live listings are checked again when the offer changes.");
        }

        ThrowIfBlocked(compliance.Violations);
        if (changes.Count == 0)
        {
            return changes;
        }

        Offer.Apply(terms);
        if (before.Lease.AvailableFrom != terms.Lease.AvailableFrom)
        {
            MoveEnd(now, settings);
        }

        _reviewFlags = [.. compliance.Flags.Order()];
        Changed(now);

        // INV-08: one event per commit (consumers skip versions they have seen), the most specific one; only an active
        // listing is visible, so edits while paused or under review raise nothing (Resume and Approve send a snapshot).
        RaiseIfActive(priceChanged ? new ListingPriceChanged(Id, before.Price, availabilityChanged, now)
            : availabilityChanged ? new ListingAvailabilityChanged(Id, now)
            : new ListingUpdated(Id, now));
        return changes;
    }

    /// <summary>
    /// Records an advertiser's edit in the history (FR-LST-10). The application calls it once per edit, after the text,
    /// photo, contact and offer changes, with the parts that changed.
    /// </summary>
    public void RecordEdit(IReadOnlyCollection<string> changes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count > 0)
        {
            Record(ListingAction.Edited, now, [.. changes.Distinct().Order(StringComparer.Ordinal)]);
        }
    }

    /// <summary>
    /// An edit of an active listing needs a moderator's look (Phase 14): Active → PendingReview, hidden from search until
    /// approved. A snapshot event of the same commit is replaced by the hide event, so the commit publishes one event
    /// (INV-08). The expiry date is kept; approval does not restart it. Hidden listings are flagged instead
    /// (<see cref="FlagForReview"/>) and go to review when they would be shown again.
    /// </summary>
    public void HoldForReview(IReadOnlyCollection<ReviewReason> reasons, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        Require(ListingState.Active, "hold for review");
        State = ListingState.PendingReview;
        AvailabilityAskedAt = null;
        _reviewFlags = [.. _reviewFlags.Union(reasons).Order()];
        Changed(now);
        Record(ListingAction.HeldForReview, now);
        var held = new ListingHeldForReview(Id, now);
        if (DomainEvents.Count > 0 && DomainEvents[^1] is ListingUpdated or ListingPriceChanged or ListingAvailabilityChanged)
        {
            ReplaceLastEvent(held);
        }
        else
        {
            Raise(held);
        }
    }

    /// <summary>
    /// Keeps the review reasons of an edit of a hidden listing (Paused, Expired, Rented or Rejected): nothing is shown
    /// now, but resuming, reposting or resubmitting it then goes to a moderator instead of straight back to search
    /// (security review H1). A paused listing stays paused, as the advertiser chose.
    /// </summary>
    public void FlagForReview(IReadOnlyCollection<ReviewReason> reasons, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        if (State is not (ListingState.Paused or ListingState.Expired or ListingState.Rented or ListingState.Rejected))
        {
            throw InvalidTransition("flag for review");
        }

        var added = reasons.Where(HoldReasons.Contains).Except(_reviewFlags).ToList();
        if (added.Count == 0)
        {
            return;
        }

        _reviewFlags = [.. _reviewFlags.Union(added).Order()];
        Changed(now);
    }

    /// <summary>
    /// Rejected → Active, PendingReview or Expired after the advertiser corrected it (Phase 14). Runs every publish check
    /// again. A listing that was published before keeps its expiry date (<see cref="Reinstate"/>), so a rejected edit
    /// cannot be used to restart the validity.
    /// </summary>
    public void Resubmit(Property property, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        Require(ListingState.Rejected, "resubmit");
        ThrowIfBlocked(Completeness(property).Concat(Standing(context.Advertiser)).Concat(context.Compliance.Violations).ToList());

        // The moderator sees again why it was held (security review L3).
        _reviewFlags = [.. context.Compliance.Flags.Union(_reviewFlags.Where(HoldReasons.Contains)).Order()];
        if (context.RequiresReview)
        {
            State = ListingState.PendingReview;
            Changed(context.Now);
            Record(ListingAction.Resubmitted, context.Now);
            return;
        }

        if (PublishedAt is null)
        {
            Publish(context.Now, context.Settings, PublicationKind.Published);
            Raise(new ListingPublished(Id, context.Now));
        }
        else
        {
            Reinstate(context.Now);
        }

        Record(ListingAction.Resubmitted, context.Now);
    }

    /// <summary>
    /// The advertiser deletes the listing from My Ads (FR-LST-08). It is kept, Archived, for the retention period; an
    /// active listing must be paused or marked rented first, so deleting never hides a visible listing without its event.
    /// Removed listings keep their state (the moderation record) and only leave My Ads. Repeating is a no-op.
    /// </summary>
    public void DeleteByAdvertiser(DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            return;
        }

        if (State is ListingState.Draft or ListingState.Active)
        {
            throw InvalidTransition("delete");
        }

        if (State is not (ListingState.Archived or ListingState.Removed))
        {
            State = ListingState.Archived;
        }

        DeletedAt = now;
        Changed(now);
        Record(ListingAction.Deleted, now);
    }

    /// <summary>
    /// Raises the expiry reminder once per validity (FR-LST-07) when an active or paused listing expires within
    /// <paramref name="window"/>. Returns <c>false</c> when not due or already raised. Phase 16 delivers it as a push
    /// notification; until then My Ads shows it.
    /// </summary>
    public bool RemindOfExpiryIfDue(DateTimeOffset now, TimeSpan window)
    {
        if (State is not (ListingState.Active or ListingState.Paused) || ExpiresAt is not { } expiresAt
            || expiresAt <= now || expiresAt - now > window || ExpiryReminderAt is not null)
        {
            return false;
        }

        ExpiryReminderAt = now;
        Changed(now);
        Raise(new ListingExpiryReminderDue(Id, AdvertiserId, expiresAt, now));
        return true;
    }

    /// <summary>
    /// Asks the advertiser of an active ad whether the room is still available, when it is time to
    /// (<see cref="AvailabilityCheckSettings"/>). Not when the ad ends before an unanswered question could pause it.
    /// Returns <c>false</c> when not due or already asked.
    /// </summary>
    public bool AskAvailabilityIfDue(DateTimeOffset now, AvailabilityCheckSettings check, ListingLifecycleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(settings);
        if (State != ListingState.Active || AvailabilityAskedAt is not null || ExpiresAt is not { } expiresAt || expiresAt <= now + check.AnswerWithin
            || (AvailabilityConfirmedAt ?? RepostedAt ?? PublishedAt) is not { } confirmed)
        {
            return false;
        }

        var moveIn = Offer.Lease.AvailableFrom;
        var movedInSince = moveIn <= settings.LocalDate(now) && settings.LocalDate(confirmed) < moveIn && now >= confirmed + check.NotWithin;
        if (now < confirmed + check.Every && !movedInSince)
        {
            return false;
        }

        AvailabilityAskedAt = now;
        Changed(now);
        Raise(new ListingAvailabilityCheckDue(Id, AdvertiserId, Paused: false, now));
        return true;
    }

    /// <summary>
    /// Active → Paused when the advertiser did not answer in time whether the room is still available. They bring it back
    /// themself (<see cref="Resume"/>). Returns <c>false</c> when not due.
    /// </summary>
    public bool PauseIfUnanswered(DateTimeOffset now, AvailabilityCheckSettings check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (State != ListingState.Active || AvailabilityAskedAt is not { } asked || now < asked + check.AnswerWithin || ExpiresAt <= now)
        {
            return false;
        }

        State = ListingState.Paused;
        Changed(now);

        // Two events of one version: Search takes only the first, notifications only the second (INV-08).
        Raise(new ListingPaused(Id, now));
        Raise(new ListingAvailabilityCheckDue(Id, AdvertiserId, Paused: true, now));
        Record(ListingAction.PausedWithoutAnswer, now);
        return true;
    }

    /// <summary>
    /// When the listing may be reposted (INV-04); null when a repost is not possible in this state. The cooldown runs
    /// from the last publication or repost in every state, so marking an ad rented and reposting it cannot bump it to
    /// the top more often (security review M1).
    /// </summary>
    public DateTimeOffset? RepostAvailableAt(DateTimeOffset now, ListingLifecycleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (State is not (ListingState.Expired or ListingState.Rented or ListingState.Active))
        {
            return null;
        }

        return (RepostedAt ?? PublishedAt) is { } last && last + settings.RepostCooldown > now ? last + settings.RepostCooldown : now;
    }

    /// <summary>What the advertiser may do now (My Ads). The commands themselves still check everything.</summary>
    public IReadOnlyList<ListingCommand> AllowedCommands(DateTimeOffset now, ListingLifecycleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        List<ListingCommand> allowed = [];
        if (DeletedAt is not null)
        {
            return allowed;
        }

        // Not while a moderator reviews it: the moderator approves what they saw (security review M2).
        if (State is not (ListingState.Archived or ListingState.Removed or ListingState.Draft or ListingState.PendingReview))
        {
            allowed.Add(ListingCommand.Edit);
        }

        switch (State)
        {
            case ListingState.Active:
                allowed.AddRange([ListingCommand.Pause, ListingCommand.MarkRented, ListingCommand.ConfirmAvailability]);
                break;
            case ListingState.Paused:
                if (ExpiresAt > now)
                {
                    allowed.Add(ListingCommand.Resume);
                }

                allowed.AddRange([ListingCommand.MarkRented, ListingCommand.ConfirmAvailability, ListingCommand.Archive]);
                break;
            case ListingState.Expired or ListingState.Rented:
                allowed.Add(ListingCommand.Archive);
                break;
            case ListingState.Rejected:
                allowed.AddRange([ListingCommand.Resubmit, ListingCommand.Archive]);
                break;
        }

        if (RepostAvailableAt(now, settings) is { } repostAt && repostAt <= now)
        {
            allowed.Add(ListingCommand.Repost);
        }

        if (State is not (ListingState.Draft or ListingState.Active))
        {
            allowed.Add(ListingCommand.Delete);
        }

        return allowed;
    }

    /// <summary>
    /// Draft → Active (auto-publish, D-11) or PendingReview when the risk check asks for it. Requires INV-01
    /// completeness, an advertiser in good standing (INV-09, INV-11) and passing compliance checks (INV-06, INV-07).
    /// The caller has checked INV-02 (no other live listing for this offer) under a lock.
    /// </summary>
    public void Submit(Property property, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        if (State != ListingState.Draft)
        {
            throw InvalidTransition("submit");
        }

        var problems = Completeness(property).Concat(Standing(context.Advertiser)).Concat(context.Compliance.Violations).ToList();
        ThrowIfBlocked(problems);

        _reviewFlags = [.. context.Compliance.Flags.Order()];
        if (context.RequiresReview)
        {
            State = ListingState.PendingReview;
            Changed(context.Now);
            Record(ListingAction.Submitted, context.Now);
            return;
        }

        Publish(context.Now, context.Settings, PublicationKind.Published);
        Raise(new ListingPublished(Id, context.Now));
        Record(ListingAction.Submitted, context.Now);
    }

    /// <summary>
    /// PendingReview → Active (moderator approval). Standing and compliance are checked again: the advertiser may have
    /// been suspended, or another offer published, while the listing waited (INV-06, INV-09, INV-11). A listing that was
    /// published before (an edit held for review, Phase 14) keeps its expiry date (<see cref="Reinstate"/>).
    /// </summary>
    public void Approve(Property property, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        Require(ListingState.PendingReview, "approve");
        ThrowIfBlocked(Completeness(property).Concat(Standing(context.Advertiser)).Concat(context.Compliance.Violations).ToList());
        _reviewFlags = [.. context.Compliance.Flags.Order()];
        if (PublishedAt is null)
        {
            Publish(context.Now, context.Settings, PublicationKind.Published);
            Raise(new ListingPublished(Id, context.Now));
        }
        else
        {
            Reinstate(context.Now);
        }

        Record(ListingAction.Approved, context.Now);
    }

    /// <summary>PendingReview → Rejected (moderator decision).</summary>
    public void Reject(DateTimeOffset now)
    {
        Require(ListingState.PendingReview, "reject");
        State = ListingState.Rejected;
        Changed(now);
        Record(ListingAction.Rejected, now);
    }

    public void Pause(DateTimeOffset now)
    {
        Require(ListingState.Active, "pause");
        State = ListingState.Paused;
        AvailabilityAskedAt = null;
        Changed(now);
        Raise(new ListingPaused(Id, now));
        Record(ListingAction.Paused, now);
    }

    /// <summary>
    /// Paused → Active, re-checking standing and compliance (INV-06, INV-11). The expiry date is kept. With
    /// <see cref="PublishContext.RequiresReview"/> (an edit made while paused was flagged) it goes to review instead;
    /// approval then shows it with the same expiry. Showing it again also says that the room is still available.
    /// </summary>
    public void Resume(Property property, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        Require(ListingState.Paused, "resume");
        if (ExpiresAt is not { } expiresAt || expiresAt <= context.Now)
        {
            throw new ListingDomainException("listing.expired", "The listing's validity has ended; repost it instead.");
        }

        ThrowIfBlocked(Standing(context.Advertiser).Concat(context.Compliance.Violations).ToList());
        AvailabilityConfirmedAt = context.Now;
        AvailabilityAskedAt = null;
        if (context.RequiresReview)
        {
            _reviewFlags = [.. context.Compliance.Flags.Union(_reviewFlags.Where(HoldReasons.Contains)).Order()];
            State = ListingState.PendingReview;
            Changed(context.Now);
            Record(ListingAction.HeldForReview, context.Now);
            return;
        }

        _reviewFlags = [.. context.Compliance.Flags.Order()];
        State = ListingState.Active;
        _publications.Add(ListingPublication.Create(Id, PublicationKind.Resumed, context.Now, ExpiresAt));
        Changed(context.Now);
        Raise(new ListingResumed(Id, context.Now));
        Record(ListingAction.Resumed, context.Now);
    }

    public void MarkRented(DateTimeOffset now)
    {
        if (State is not (ListingState.Active or ListingState.Paused))
        {
            throw InvalidTransition("mark as rented");
        }

        State = ListingState.Rented;
        Changed(now);
        Raise(new ListingMarkedRented(Id, now));
        Record(ListingAction.MarkedRented, now);
    }

    /// <summary>Active/Paused → Expired once the validity has elapsed (INV-05). Returns <c>false</c> if not due.</summary>
    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (State is not (ListingState.Active or ListingState.Paused) || ExpiresAt > now)
        {
            return false;
        }

        State = ListingState.Expired;
        Changed(now);
        Raise(new ListingExpired(Id, now));
        Record(ListingAction.Expired, now);
        return true;
    }

    /// <summary>
    /// Repost (INV-03, INV-04): from Expired, Rented or Active after the cooldown. Keeps the listing ID, applies the
    /// confirmed price and availability, restarts the validity and records the repost. The caller has checked INV-02.
    /// With <see cref="PublishContext.RequiresReview"/> (content edited while hidden was flagged) the listing waits for a
    /// moderator instead of going live; approval keeps the new validity (security review H1).
    /// </summary>
    public void Repost(Property property, RepostConfirmation confirmation, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(confirmation);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        if (State is not (ListingState.Expired or ListingState.Rented or ListingState.Active))
        {
            throw InvalidTransition("repost");
        }

        var lastRepostOrPublish = RepostedAt ?? PublishedAt;
        if (lastRepostOrPublish is { } last && context.Now < last + context.Settings.RepostCooldown)
        {
            throw new ListingDomainException("listing.repost_cooldown", $"The listing can be reposted again from {last + context.Settings.RepostCooldown:u}.");
        }

        var terms = Offer.ToTerms() with
        {
            Price = confirmation.Price,
            Lease = Offer.Lease with { AvailableFrom = confirmation.AvailableFrom },
        };
        terms.Validate(property);
        ThrowIfBlocked(Completeness(property).Concat(Standing(context.Advertiser)).Concat(context.Compliance.Violations).ToList());

        var from = State;
        Offer.Apply(terms);
        RepostedAt = context.Now;
        RepostCount++;
        _reposts.Add(ListingRepost.Create(Id, from, confirmation, context.Now));
        if (context.RequiresReview)
        {
            _reviewFlags = [.. context.Compliance.Flags.Union(_reviewFlags.Where(HoldReasons.Contains)).Order()];
            State = ListingState.PendingReview;
            ExpiresAt = context.Settings.EndOf(context.Now, Offer.Lease.AvailableFrom);
            ExpiryReminderAt = null;
            AvailabilityAskedAt = null;
            AvailabilityConfirmedAt = context.Now;
            Changed(context.Now);
            Record(ListingAction.Reposted, context.Now);
            Record(ListingAction.HeldForReview, context.Now);
            if (from == ListingState.Active)
            {
                Raise(new ListingHeldForReview(Id, context.Now));
            }

            return;
        }

        _reviewFlags = [.. context.Compliance.Flags.Order()];
        Publish(context.Now, context.Settings, PublicationKind.Reposted, keepPublishedAt: true);
        Raise(new ListingReposted(Id, RepostCount, context.Now));
        Record(ListingAction.Reposted, context.Now);
    }

    public void ConfirmAvailability(DateTimeOffset now)
    {
        if (State is not (ListingState.Active or ListingState.Paused))
        {
            throw InvalidTransition("confirm availability of");
        }

        AvailabilityConfirmedAt = now;
        AvailabilityAskedAt = null;
        Changed(now);
        Raise(new ListingAvailabilityConfirmed(Id, now));
        Record(ListingAction.AvailabilityConfirmed, now);
    }

    /// <summary>Expired, Rented, Paused or Rejected → Archived (no longer shown to the advertiser as current).</summary>
    public void Archive(DateTimeOffset now)
    {
        if (State is not (ListingState.Expired or ListingState.Rented or ListingState.Paused or ListingState.Rejected))
        {
            throw InvalidTransition("archive");
        }

        // Every source state is already hidden from search, so no event is needed.
        State = ListingState.Archived;
        Changed(now);
        Record(ListingAction.Archived, now);
    }

    /// <summary>
    /// The advertiser's account is being deleted (FR-ACC-05): the listing leaves the marketplace for good. Active
    /// listings are paused first (the visibility event hides them in search), then everything ends Archived. Already
    /// archived or removed listings stay as they are; drafts are deleted instead (<see cref="EnsureDeletable"/>).
    /// </summary>
    public void CloseForAccountDeletion(DateTimeOffset now)
    {
        switch (State)
        {
            case ListingState.Active:
                Pause(now);
                Archive(now);
                break;
            case ListingState.Paused or ListingState.Expired or ListingState.Rented or ListingState.Rejected:
                Archive(now);
                break;
            case ListingState.PendingReview:
                // Never visible, so no event; there is no review to wait for once the account is gone.
                State = ListingState.Archived;
                Changed(now);
                Record(ListingAction.Archived, now);
                break;
            case ListingState.Archived or ListingState.Removed:
                break;
            default:
                throw InvalidTransition("close");
        }
    }

    /// <summary>Active/Paused → Removed by moderation.</summary>
    public void Remove(string reasonCode, DateTimeOffset now)
    {
        // A code, never free text: it goes into events and must not carry personal data (security review L4).
        if (reasonCode is null || !System.Text.RegularExpressions.Regex.IsMatch(reasonCode, @"\A[a-z][a-z0-9_.]{1,59}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            throw new ListingDomainException("listing.removal_reason_required", "A removal reason code (lower-case letters, digits, '_' and '.') is required.");
        }

        if (State is not (ListingState.Active or ListingState.Paused))
        {
            throw InvalidTransition("remove");
        }

        State = ListingState.Removed;
        RemovalReason = reasonCode;
        AvailabilityAskedAt = null;
        Changed(now);
        Raise(new ListingRemoved(Id, RemovalReason, now));
        Record(ListingAction.Removed, now);
    }

    /// <summary>
    /// Takes one photo out of an ad that is live or waiting for review, the states in which moderators see the photos. The
    /// ad stays as it is, also without any photo; the next photo becomes the cover.
    /// </summary>
    public void RemovePhotoByModerator(Guid photoId, DateTimeOffset now)
    {
        if (State is not (ListingState.Active or ListingState.PendingReview))
        {
            throw InvalidTransition("remove a photo of");
        }

        if (!_photoIds.Contains(photoId))
        {
            throw new ListingDomainException("listing.photo_not_found", "The listing does not show this photo.");
        }

        SetPhotos([.. _photoIds.Where(p => p != photoId)], now);
        Record(ListingAction.Edited, now, [ListingChange.PhotoRemovedByModerator]);
    }

    /// <summary>
    /// Removed → Paused after an accepted appeal (ADR-0025): the advertiser shows it again themself, with the normal checks
    /// and the same expiry date. It becomes Expired when that date has passed or <paramref name="offerIsLive"/> (another
    /// live listing advertises the same offer by now, INV-02). It was hidden and stays hidden, so there is no event.
    /// </summary>
    public void RestoreAfterAppeal(bool offerIsLive, DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            throw InvalidTransition("restore");
        }

        Require(ListingState.Removed, "restore");
        State = offerIsLive || ExpiresAt is not { } expiresAt || expiresAt <= now ? ListingState.Expired : ListingState.Paused;
        RemovalReason = null;
        Changed(now);
        Record(ListingAction.Restored, now);
    }

    /// <summary>Only drafts can be deleted (others are archived).</summary>
    public void EnsureDeletable()
    {
        if (State != ListingState.Draft)
        {
            throw InvalidTransition("delete");
        }
    }

    /// <summary>INV-01: what a listing needs before it can be published.</summary>
    private IEnumerable<Violation> Completeness(Property property)
    {
        if (property.Rooms.Count == 0 || Offer.RoomIds.Count == 0)
        {
            yield return new Violation("listing.rooms_required", "Add at least one room to the offer.");
        }

        if (_contactChannels.Count == 0)
        {
            yield return new Violation("listing.contact_required", "Choose at least one way for tenants to contact you.");
        }
    }

    private static IEnumerable<Violation> Standing(AdvertiserStanding advertiser)
    {
        if (advertiser.IsSuspended)
        {
            yield return new Violation("listing.advertiser_suspended", "The advertiser account is suspended.");
        }

        if (!advertiser.DeclarationsAccepted)
        {
            yield return new Violation("listing.declarations_required", "Accept the advertiser declarations first.");
        }

        if (advertiser.Type == AdvertiserType.Agent && !advertiser.HasCeaNumber)
        {
            yield return new Violation("listing.cea_number_required", "Agents need a CEA registration number on their profile (C-05).");
        }
    }

    private void Publish(DateTimeOffset now, ListingLifecycleSettings settings, PublicationKind kind, bool keepPublishedAt = false)
    {
        State = ListingState.Active;
        if (!keepPublishedAt || PublishedAt is null)
        {
            PublishedAt = now;
        }

        ExpiresAt = settings.EndOf(now, Offer.Lease.AvailableFrom);
        ExpiryReminderAt = null;
        AvailabilityConfirmedAt = now;
        AvailabilityAskedAt = null;
        _publications.Add(ListingPublication.Create(Id, kind, now, ExpiresAt));
        Changed(now);
    }

    /// <summary>
    /// The end follows a new move-in date, counted from the last post or repost. A date that has passed counts as today, so
    /// correcting an old one never ends the ad at once.
    /// </summary>
    private void MoveEnd(DateTimeOffset now, ListingLifecycleSettings settings)
    {
        if ((RepostedAt ?? PublishedAt) is not { } posted || ExpiresAt is not { } before)
        {
            return;
        }

        var today = settings.LocalDate(now);
        var moveIn = Offer.Lease.AvailableFrom;
        ExpiresAt = settings.EndOf(posted, moveIn > today ? moveIn : today);
        if (ExpiresAt > before)
        {
            ExpiryReminderAt = null;
        }
    }

    /// <summary>
    /// Back from review or rejection to where a published listing was, keeping its expiry date: Active, or Expired when
    /// the validity ended meanwhile (the expiry event is harmless for a listing that was hidden anyway).
    /// </summary>
    private void Reinstate(DateTimeOffset now)
    {
        if (ExpiresAt is not { } expiresAt || expiresAt <= now)
        {
            State = ListingState.Expired;
            Changed(now);
            Raise(new ListingExpired(Id, now));
            return;
        }

        State = ListingState.Active;
        _publications.Add(ListingPublication.Create(Id, PublicationKind.Reinstated, now, ExpiresAt));
        Changed(now);
        Raise(new ListingPublished(Id, now));
    }

    private void Record(ListingAction action, DateTimeOffset now, string[]? changes = null)
    {
        var price = action == ListingAction.Reposted || changes?.Contains(ListingChange.Price) == true ? Offer.PriceAmount : (decimal?)null;
        _history.Add(ListingHistoryEntry.Create(Id, action, State, now, changes, price));
    }

    private static void EnsureSameOffer(OfferTerms before, OfferTerms after)
    {
        if (after.Arrangement != before.Arrangement || !after.RoomIds.Order().SequenceEqual(before.RoomIds.Order()))
        {
            throw new ListingDomainException("listing.offer_identity_locked", "The rooms and arrangement of a published listing cannot change; create a new listing instead.");
        }
    }

    private void Edited(DateTimeOffset now, Func<IDomainEvent> liveEvent)
    {
        Changed(now);
        if (State == ListingState.Active)
        {
            RaiseIfActive(liveEvent());
        }
    }

    /// <summary>
    /// Raises a snapshot event for an active listing, replacing an earlier snapshot event of the same commit, so a commit
    /// never publishes two events with one aggregate version.
    /// </summary>
    private void RaiseIfActive(IDomainEvent domainEvent)
    {
        if (State != ListingState.Active)
        {
            return;
        }

        if (DomainEvents.Count > 0 && DomainEvents[^1] is ListingUpdated or ListingPriceChanged or ListingAvailabilityChanged)
        {
            ReplaceLastEvent(domainEvent is ListingUpdated ? DomainEvents[^1] : domainEvent);
            return;
        }

        Raise(domainEvent);
    }

    private void EnsureProperty(Property property)
    {
        if (property.Id != PropertyId)
        {
            throw new ArgumentException("The property is not the listing's property.", nameof(property));
        }
    }

    private void EnsureNotFinal()
    {
        if (State is ListingState.Archived or ListingState.Removed)
        {
            throw InvalidTransition("edit");
        }
    }

    private void Require(ListingState state, string action)
    {
        if (State != state)
        {
            throw InvalidTransition(action);
        }
    }

    private ListingDomainException InvalidTransition(string action) =>
        new("listing.invalid_state", $"Cannot {action} a listing that is {WireText.Of(State)}.");

    private static void ThrowIfBlocked(IReadOnlyList<Violation> violations)
    {
        if (violations.Count > 0)
        {
            throw new ListingDomainException("listing.publish_blocked", string.Join(" ", violations.Select(v => v.Message)), violations);
        }
    }
}
