namespace ShweEain.Listing.Domain;

public enum AdvertiserType
{
    Owner = 0,
    AuthorisedTenant = 1,
    Agent = 2,
}

/// <summary>
/// What the Profile and Moderation contexts know about the advertiser at the time of a command (INV-01 declarations,
/// INV-09 CEA number, INV-11 suspension). Supplied by the application layer.
/// </summary>
public sealed record AdvertiserStanding(AdvertiserType Type, bool HasCeaNumber, bool IsSuspended, bool DeclarationsAccepted);

/// <summary>Lifecycle durations from configuration (INV-04, INV-05), never hard-coded.</summary>
public sealed record ListingLifecycleSettings
{
    public ListingLifecycleSettings(TimeSpan validity, TimeSpan repostCooldown)
    {
        if (validity <= TimeSpan.Zero || repostCooldown < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(validity), "Validity must be positive and the cooldown not negative.");
        }

        Validity = validity;
        RepostCooldown = repostCooldown;
    }

    public TimeSpan Validity { get; }

    public TimeSpan RepostCooldown { get; }

    /// <summary>An ad stays online until this long after its move-in date, when that is later than <see cref="Validity"/>.</summary>
    public TimeSpan AfterMoveIn { get; init; }

    /// <summary>The longest an ad stays online after one post or repost, whatever its move-in date; never less than <see cref="Validity"/>.</summary>
    public TimeSpan MaxValidity
    {
        get => field > Validity ? field : Validity;
        init;
    }

    /// <summary>The time zone of "today" and of move-in dates.</summary>
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Utc;

    /// <summary>
    /// INV-05: when an ad posted at <paramref name="postedAt"/> ends: after its validity or some days after its move-in
    /// date, whichever is later, but never after <see cref="MaxValidity"/>. It ends at the time of day it was posted.
    /// </summary>
    public DateTimeOffset EndOf(DateTimeOffset postedAt, DateOnly availableFrom)
    {
        var untilMoveIn = TimeSpan.FromDays(availableFrom.DayNumber - LocalDate(postedAt).DayNumber) + AfterMoveIn;
        var days = untilMoveIn > Validity ? untilMoveIn : Validity;
        return postedAt + (days < MaxValidity ? days : MaxValidity);
    }

    public DateOnly LocalDate(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);
}

/// <summary>
/// When an advertiser is asked whether the room is still available: <paramref name="Every"/> since they last said so (or
/// posted), and on the move-in date unless they said so within <paramref name="NotWithin"/>. Without an answer for
/// <paramref name="AnswerWithin"/> the ad is paused.
/// </summary>
public sealed record AvailabilityCheckSettings(TimeSpan Every, TimeSpan AnswerWithin, TimeSpan NotWithin);

/// <summary>Why a listing is published but needs a moderator's look (INV-06, INV-07).</summary>
public enum ReviewReason
{
    /// <summary>An occupancy figure of the property is unknown, so the cap could not be checked.</summary>
    OccupancyUnverified = 0,

    /// <summary>No approved occupancy rule applies to this property.</summary>
    OccupancyRuleMissing = 1,

    /// <summary>No approved minimum-lease rule applies to this HDB flat.</summary>
    LeaseRuleMissing = 2,

    /// <summary>The title or description seems to contain a phone number, e-mail address or messaging handle (Phase 13).</summary>
    ContactDetailsInText = 3,

    /// <summary>The title or description contains a web link.</summary>
    LinkInText = 4,

    /// <summary>The title or description seems to contain a unit number (INV-10: the unit number is never public).</summary>
    UnitNumberInText = 5,

    /// <summary>A photo or the offer looks like another advertiser's listing (FR-LST-11).</summary>
    PossibleDuplicate = 6,

    /// <summary>The advertiser's first listing.</summary>
    FirstListing = 7,

    /// <summary>Every new listing is reviewed (configuration <c>Listing:ReviewMode = all</c>).</summary>
    ReviewAll = 8,

    /// <summary>The title or description has a word from the list of offensive ones (Core.Api, <c>OffensiveWords</c>).</summary>
    OffensiveWordInText = 9,

    /// <summary>The title or description seems to name a person (Core.Api, <c>PersonNames</c>).</summary>
    NameInText = 10,
}

/// <summary>The regulatory values that apply to a property today (approved rules only; unknown = no rule).</summary>
public sealed record ApplicableRules(Known<int> MaxOccupancy, Known<int> MinLeaseMonths)
{
    public static readonly ApplicableRules None = new(default, default);
}

/// <summary>A reason publishing is blocked, with a stable code and an explanation for the advertiser.</summary>
public sealed record Violation(string Code, string Message);

/// <summary>The outcome of the compliance checks: blocking violations and non-blocking review flags.</summary>
public sealed record ComplianceResult(IReadOnlyList<Violation> Violations, IReadOnlySet<ReviewReason> Flags)
{
    public bool IsBlocked => Violations.Count > 0;
}

/// <summary>
/// Regulatory checks run on publish, resume, repost and live edits (INV-06, INV-07). Pure: the caller loads the
/// property (locked), the other live offers of that property and the applicable rules.
/// </summary>
public static class ListingCompliance
{
    public static ComplianceResult Evaluate(Property property, OfferTerms offer, IReadOnlyList<Occupancy> otherLiveOffers, ApplicableRules rules)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(otherLiveOffers);
        ArgumentNullException.ThrowIfNull(rules);

        var violations = new List<Violation>();
        var flags = new HashSet<ReviewReason>();
        CheckOccupancy(property, offer, otherLiveOffers, rules, violations, flags);
        CheckHdb(property, offer, rules, violations, flags);
        return new ComplianceResult(violations, flags);
    }

    /// <summary>
    /// INV-06: the whole property's people (every live offer's maximum, including this one, plus the residents who are
    /// not advertised) must not exceed the cap. Unknown figures or a missing rule do not block; they flag. A known
    /// lower bound above the cap still blocks.
    /// </summary>
    private static void CheckOccupancy(Property property, OfferTerms offer, IReadOnlyList<Occupancy> others, ApplicableRules rules, List<Violation> violations, HashSet<ReviewReason> flags)
    {
        var figures = others.Select(o => o.Max).Append(offer.Occupancy.Max).Append(property.OtherOccupants).ToList();
        var knownTotal = figures.Where(f => f.IsKnown).Sum(f => f.Value);
        var allKnown = figures.All(f => f.IsKnown);

        if (!allKnown)
        {
            flags.Add(ReviewReason.OccupancyUnverified);
        }

        if (!rules.MaxOccupancy.IsKnown)
        {
            flags.Add(ReviewReason.OccupancyRuleMissing);
            return;
        }

        if (knownTotal > rules.MaxOccupancy.Value)
        {
            violations.Add(new Violation(
                "listing.occupancy_cap_exceeded",
                $"The property would have {(allKnown ? string.Empty : "at least ")}{knownTotal} occupants across its live offers and other residents; the rule in force allows {rules.MaxOccupancy.Value}."));
        }
    }

    /// <summary>
    /// INV-07: HDB minimum lease from rule data. A room ad must say whether the owner lives there; both answers pass
    /// (owner, 2026-12-30): with approval to rent out the whole flat the owner may live elsewhere (C-01).
    /// </summary>
    private static void CheckHdb(Property property, OfferTerms offer, ApplicableRules rules, List<Violation> violations, HashSet<ReviewReason> flags)
    {
        if (property.PropertyType != PropertyType.Hdb)
        {
            return;
        }

        if (offer.Arrangement != Arrangement.EntireProperty && property.OwnerStaying == YesNoUnknown.Unknown)
        {
            violations.Add(new Violation("listing.owner_staying_required", "Say whether the owner lives in the flat."));
        }

        if (!rules.MinLeaseMonths.IsKnown)
        {
            flags.Add(ReviewReason.LeaseRuleMissing);
        }
        else if (!offer.Lease.MinMonths.IsKnown)
        {
            violations.Add(new Violation(
                "listing.min_lease_required",
                $"State the minimum lease: HDB rentals need at least {rules.MinLeaseMonths.Value} months."));
        }
        else if (offer.Lease.MinMonths.Value < rules.MinLeaseMonths.Value)
        {
            violations.Add(new Violation(
                "listing.min_lease_too_short",
                $"HDB rentals need a minimum lease of at least {rules.MinLeaseMonths.Value} months."));
        }
    }
}

/// <summary>Everything a publish, resume or repost decision needs besides the listing itself.</summary>
public sealed record PublishContext(
    DateTimeOffset Now,
    AdvertiserStanding Advertiser,
    ListingLifecycleSettings Settings,
    ComplianceResult Compliance,
    bool RequiresReview = false);

/// <summary>Price and availability the advertiser confirms when reposting (INV-03).</summary>
public sealed record RepostConfirmation(Price Price, DateOnly AvailableFrom);

// Domain events. The application turns them into integration events (DOMAIN_EVENTS.md §4) with a full snapshot.

public sealed record ListingPublished(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingUpdated(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingPriceChanged(Guid ListingId, Price PreviousPrice, bool AvailabilityChanged, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingAvailabilityChanged(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingAvailabilityConfirmed(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingReposted(Guid ListingId, int RepostCount, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingPaused(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingResumed(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingMarkedRented(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingExpired(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ListingRemoved(Guid ListingId, string ReasonCode, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record PropertyUpdated(Guid PropertyId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>An edit of a published listing is held for review (Phase 14): it leaves search until approved.</summary>
public sealed record ListingHeldForReview(Guid ListingId, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>The listing expires soon (FR-LST-07); Phase 16 turns it into a push notification for the advertiser.</summary>
public sealed record ListingExpiryReminderDue(Guid ListingId, Guid AdvertiserId, DateTimeOffset ExpiresAt, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// The advertiser is asked whether the room is still available, or (<paramref name="Paused"/>) told that the ad was paused
/// because they did not answer.
/// </summary>
public sealed record ListingAvailabilityCheckDue(Guid ListingId, Guid AdvertiserId, bool Paused, DateTimeOffset OccurredAt) : IDomainEvent;
