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

    private readonly List<ListingPublication> _publications = [];
    private readonly List<ListingRepost> _reposts = [];
    private List<ContactChannel> _contactChannels = [];
    private List<ReviewReason> _reviewFlags = [];
    private List<Guid> _photoIds = [];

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

    public bool SetContactChannels(IReadOnlyCollection<ContactChannel> channels, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(channels);
        EnsureNotFinal();
        if (channels.Any(c => !Enum.IsDefined(c)))
        {
            throw new ListingDomainException("listing.contact_channel_invalid", "Unknown contact channel.");
        }

        var ordered = channels.Distinct().Order().ToList();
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
    public void ChangeOffer(Property property, OfferTerms terms, ComplianceResult? compliance, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(terms);
        EnsureNotFinal();
        EnsureProperty(property);
        terms.Validate(property);

        if (State is ListingState.Draft or ListingState.Rejected)
        {
            OfferKey = OfferTerms.OfferKey(property.Id, terms.RoomIds, terms.Arrangement);
            Offer.Apply(terms);
            Changed(now);
            return;
        }

        if (State is not (ListingState.Active or ListingState.Paused or ListingState.PendingReview))
        {
            throw InvalidTransition("change the offer of");
        }

        var before = Offer.ToTerms();
        if (terms.Arrangement != before.Arrangement || !terms.RoomIds.Order().SequenceEqual(before.RoomIds.Order()))
        {
            throw new ListingDomainException("listing.offer_identity_locked", "The rooms and arrangement of a published listing cannot change; create a new listing instead.");
        }

        if (compliance is null)
        {
            throw new ArgumentNullException(nameof(compliance), "Live listings are checked again when the offer changes.");
        }

        ThrowIfBlocked(compliance.Violations);
        var priceChanged = before.Price != terms.Price || before.Deposit != terms.Deposit || before.AgentFee != terms.AgentFee || before.Utilities != terms.Utilities;
        var availabilityChanged = before.Lease != terms.Lease || before.Occupancy != terms.Occupancy;
        var otherChanged = before.Rules != terms.Rules || !before.AmenityIds.SequenceEqual(terms.AmenityIds.Order());
        if (!priceChanged && !availabilityChanged && !otherChanged)
        {
            return;
        }

        Offer.Apply(terms);
        _reviewFlags = [.. compliance.Flags.Order()];
        Changed(now);

        // INV-08: one event per commit (consumers skip versions they have seen), the most specific one; only an active
        // listing is visible, so edits while paused or under review raise nothing (Resume and Approve send a snapshot).
        RaiseIfActive(priceChanged ? new ListingPriceChanged(Id, before.Price, availabilityChanged, now)
            : availabilityChanged ? new ListingAvailabilityChanged(Id, now)
            : new ListingUpdated(Id, now));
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
            return;
        }

        Publish(context.Now, context.Settings, PublicationKind.Published);
        Raise(new ListingPublished(Id, context.Now));
    }

    /// <summary>
    /// PendingReview → Active (moderator approval). Standing and compliance are checked again: the advertiser may have
    /// been suspended, or another offer published, while the listing waited (INV-06, INV-09, INV-11).
    /// </summary>
    public void Approve(Property property, PublishContext context)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(context);
        EnsureProperty(property);
        Require(ListingState.PendingReview, "approve");
        ThrowIfBlocked(Completeness(property).Concat(Standing(context.Advertiser)).Concat(context.Compliance.Violations).ToList());
        _reviewFlags = [.. context.Compliance.Flags.Order()];
        Publish(context.Now, context.Settings, PublicationKind.Published);
        Raise(new ListingPublished(Id, context.Now));
    }

    /// <summary>PendingReview → Rejected (moderator decision).</summary>
    public void Reject(DateTimeOffset now)
    {
        Require(ListingState.PendingReview, "reject");
        State = ListingState.Rejected;
        Changed(now);
    }

    /// <summary>Rejected → Draft, so the advertiser can fix and resubmit.</summary>
    public void ReturnToDraft(DateTimeOffset now)
    {
        Require(ListingState.Rejected, "return to draft");
        State = ListingState.Draft;
        Changed(now);
    }

    public void Pause(DateTimeOffset now)
    {
        Require(ListingState.Active, "pause");
        State = ListingState.Paused;
        Changed(now);
        Raise(new ListingPaused(Id, now));
    }

    /// <summary>Paused → Active, re-checking standing and compliance (INV-06, INV-11). The expiry date is kept.</summary>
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
        _reviewFlags = [.. context.Compliance.Flags.Order()];
        State = ListingState.Active;
        _publications.Add(ListingPublication.Create(Id, PublicationKind.Resumed, context.Now, ExpiresAt));
        Changed(context.Now);
        Raise(new ListingResumed(Id, context.Now));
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
        return true;
    }

    /// <summary>
    /// Repost (INV-03, INV-04): from Expired or Rented, or from Active after the cooldown. Keeps the listing ID, applies
    /// the confirmed price and availability, restarts the validity and records the repost. The caller has checked INV-02.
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
        if (State == ListingState.Active && lastRepostOrPublish is { } last && context.Now < last + context.Settings.RepostCooldown)
        {
            throw new ListingDomainException("listing.repost_cooldown", $"An active listing can be reposted again from {last + context.Settings.RepostCooldown:u}.");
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
        _reviewFlags = [.. context.Compliance.Flags.Order()];
        RepostedAt = context.Now;
        RepostCount++;
        _reposts.Add(ListingRepost.Create(Id, from, confirmation, context.Now));
        Publish(context.Now, context.Settings, PublicationKind.Reposted, keepPublishedAt: true);
        Raise(new ListingReposted(Id, RepostCount, context.Now));
    }

    public void ConfirmAvailability(DateTimeOffset now)
    {
        if (State is not (ListingState.Active or ListingState.Paused))
        {
            throw InvalidTransition("confirm availability of");
        }

        AvailabilityConfirmedAt = now;
        Changed(now);
        Raise(new ListingAvailabilityConfirmed(Id, now));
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
        Changed(now);
        Raise(new ListingRemoved(Id, RemovalReason, now));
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

        ExpiresAt = now + settings.Validity;
        AvailabilityConfirmedAt = now;
        _publications.Add(ListingPublication.Create(Id, kind, now, ExpiresAt));
        Changed(now);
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
