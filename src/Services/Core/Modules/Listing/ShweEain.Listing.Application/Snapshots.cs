using System.Text.Json;
using ShweEain.Listing.Domain;
using ListingAggregate = ShweEain.Listing.Domain.Listing;

namespace ShweEain.Listing.Application;

// Integration-event payloads (DOMAIN_EVENTS.md §2, §4). They carry state, not deltas, so the search indexer can
// rebuild a row from one event. Enum values are snake_case text; null means unknown (never 0 or false). No contact
// details or other personal data beyond IDs. Fields owned by other contexts (advertiser type, verification) are not
// included: the indexer takes them from profile events (Phase 07). Photo IDs (Phase 13) are the listing's own list of
// Media IDs; no file names or addresses.

public sealed record MoneyPayload(decimal Amount, string Currency);

public sealed record PricePayload(decimal Amount, string Currency, string Basis, string Period);

public sealed record RoomPayload(Guid RoomId, string RoomType, string BathroomType, string BedType, string Furnishing, int? MaxOccupancy);

public sealed record PointPayload(double Latitude, double Longitude);

public sealed record ListingSnapshot(
    Guid ListingId,
    Guid PropertyId,
    Guid AdvertiserId,
    string CountryCode,
    string State,
    PointPayload Location,
    string PostalCode,
    string PropertyType,
    string FlatType,
    decimal? FloorAreaSqm,
    string OwnerStaying,
    int? OtherOccupants,
    string Arrangement,
    IReadOnlyList<RoomPayload> Rooms,
    PricePayload Price,
    string DepositStatus,
    decimal? DepositAmount,
    decimal? DepositMonths,
    string AgentFeeStatus,
    decimal? AgentFeeAmount,
    string UtilitiesStatus,
    decimal? UtilitiesAmount,
    int? MaxOccupancy,
    int? CurrentOccupants,
    int? AvailableSpaces,
    DateOnly AvailableFrom,
    int? MinLeaseMonths,
    int? MaxLeaseMonths,
    string CookingPolicy,
    string SmokingPolicy,
    string VisitorPolicy,
    string PetPolicy,
    IReadOnlyList<int> AmenityIds,
    string? TitleMy,
    string? TitleEn,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RepostedAt,
    int RepostCount,
    DateTimeOffset? AvailabilityConfirmedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<Guid>? PhotoIds = null,
    IReadOnlyList<string>? ContactChannels = null,
    string? ForGender = null,
    string? Couples = null,
    string? Aircon = null,
    string? Floor = null)
{
    public static ListingSnapshot From(ListingAggregate listing, Property property)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(property);
        var offer = listing.Offer;
        var rooms = property.Rooms.Where(r => offer.RoomIds.Contains(r.Id))
            .OrderBy(r => r.Id)
            .Select(r => new RoomPayload(r.Id, WireText.Of(r.RoomType), WireText.Of(r.BathroomType), WireText.Of(r.BedType), WireText.Of(r.Furnishing), r.MaxOccupancy.AsNullable()))
            .ToList();
        var price = offer.Price;
        return new ListingSnapshot(
            listing.Id,
            property.Id,
            listing.AdvertiserId,
            listing.CountryCode,
            WireText.Of(listing.State),
            new PointPayload(property.PublicPoint.Latitude, property.PublicPoint.Longitude),
            property.Address.PostalCode,
            WireText.Of(property.PropertyType),
            WireText.Of(property.FlatType),
            property.FloorAreaSqm.AsNullable(),
            WireText.Of(property.OwnerStaying),
            property.OtherOccupants.AsNullable(),
            WireText.Of(offer.Arrangement),
            rooms,
            new PricePayload(price.Money.Amount, price.Money.Currency, WireText.Of(price.Basis), WireText.Of(price.Period)),
            WireText.Of(offer.Deposit.Status),
            offer.Deposit.Amount,
            offer.Deposit.Months,
            WireText.Of(offer.AgentFee.Status),
            offer.AgentFee.Amount,
            WireText.Of(offer.Utilities.Status),
            offer.Utilities.Amount,
            offer.Occupancy.Max.AsNullable(),
            offer.Occupancy.Current.AsNullable(),
            offer.Occupancy.Available.AsNullable(),
            offer.Lease.AvailableFrom,
            offer.Lease.MinMonths.AsNullable(),
            offer.Lease.MaxMonths.AsNullable(),
            WireText.Of(offer.Rules.Cooking),
            WireText.Of(offer.Rules.Smoking),
            WireText.Of(offer.Rules.Visitors),
            WireText.Of(offer.Rules.Pets),
            offer.AmenityIds,
            listing.Title?.My,
            listing.Title?.En,
            listing.PublishedAt,
            listing.ExpiresAt,
            listing.RepostedAt,
            listing.RepostCount,
            listing.AvailabilityConfirmedAt,
            listing.UpdatedAt,
            listing.PhotoIds,
            [.. listing.ContactChannels.Select(WireText.Of)],
            Said(offer.Rules.ForGender),
            Said(offer.Rules.Couples),
            Said(offer.Rules.Aircon),
            Said(offer.Floor));
    }

    /// <summary>Null for "unknown", which is 0 in these enums.</summary>
    private static string? Said<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        EqualityComparer<TEnum>.Default.Equals(value, default) ? null : WireText.Of(value);
}

public sealed record SnapshotData(ListingSnapshot Snapshot, object? Extras);

public sealed record VisibilityData(Guid ListingId, string? ReasonCode);

/// <summary>For the advertiser's notification (Phase 16): IDs and the expiry time only.</summary>
public sealed record ExpiryReminderData(Guid ListingId, Guid AdvertiserId, DateTimeOffset ExpiresAt);

/// <summary>For the advertiser's notification: <c>step</c> is <c>ask</c>, or <c>paused</c> when they did not answer.</summary>
public sealed record AvailabilityCheckData(Guid ListingId, Guid AdvertiserId, string Step);

/// <summary>Turns domain events into outbox rows with the DOMAIN_EVENTS.md §2 envelope.</summary>
public static class IntegrationEvents
{
    public const string NormalPriority = "normal";
    public const string VisibilityPriority = "visibility";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static OutboxMessage ForListing(ListingAggregate listing, Property property, IDomainEvent domainEvent, string? correlationId)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(domainEvent);
        object Snapshot(object? extras = null) => new SnapshotData(ListingSnapshot.From(listing, property), extras);

        // One shape for every event (DOMAIN_EVENTS.md §2): "state, not deltas". Events that change the indexed row carry
        // data.snapshot; visibility events carry only the ID, because the indexer removes the row whatever it holds.
        (string Type, string Priority, object Data) mapped = domainEvent switch
        {
            ListingPublished => ("listing.published", NormalPriority, Snapshot()),
            ListingUpdated => ("listing.updated", NormalPriority, Snapshot()),
            ListingPriceChanged e => ("listing.price_changed", NormalPriority, Snapshot(new
            {
                PreviousPrice = new PricePayload(e.PreviousPrice.Money.Amount, e.PreviousPrice.Money.Currency, WireText.Of(e.PreviousPrice.Basis), WireText.Of(e.PreviousPrice.Period)),
                e.AvailabilityChanged,
            })),
            ListingAvailabilityChanged => ("listing.availability_changed", NormalPriority, Snapshot()),
            ListingAvailabilityConfirmed e => ("listing.availability_confirmed", NormalPriority, Snapshot(new { ConfirmedAt = e.OccurredAt })),
            ListingReposted e => ("listing.reposted", NormalPriority, Snapshot(new { RepostedAt = e.OccurredAt, e.RepostCount })),
            ListingResumed => ("listing.resumed", NormalPriority, Snapshot()),
            ListingPaused => ("listing.paused", VisibilityPriority, new VisibilityData(listing.Id, null)),
            ListingMarkedRented => ("listing.marked_rented", VisibilityPriority, new VisibilityData(listing.Id, null)),
            ListingExpired => ("listing.expired", VisibilityPriority, new VisibilityData(listing.Id, null)),
            ListingRemoved e => ("listing.removed", VisibilityPriority, new VisibilityData(listing.Id, e.ReasonCode)),
            ListingHeldForReview => ("listing.held_for_review", VisibilityPriority, new VisibilityData(listing.Id, null)),
            ListingExpiryReminderDue e => ("listing.expiry_reminder_due", NormalPriority, new ExpiryReminderData(listing.Id, e.AdvertiserId, e.ExpiresAt)),
            ListingAvailabilityCheckDue e => ("listing.availability_check_due", NormalPriority, new AvailabilityCheckData(listing.Id, e.AdvertiserId, e.Paused ? "paused" : "ask")),
            _ => throw new ArgumentOutOfRangeException(nameof(domainEvent), domainEvent.GetType().Name, "Not a listing event."),
        };

        return Envelope(mapped.Type, mapped.Priority, listing.Id, listing.Version, listing.CountryCode, domainEvent.OccurredAt, correlationId, mapped.Data);
    }

    public const string SnapshotRepublished = "listing.snapshot_republished";
    public const string HiddenRepublished = "listing.hidden_republished";

    /// <summary>
    /// The listing's current state again, same aggregate version (reconciliation and rebuild, DOMAIN_EVENTS.md §7). Only
    /// Search consumes these; they are not lifecycle events.
    /// </summary>
    public static OutboxMessage Republished(ListingAggregate listing, Property? property, DateTimeOffset now, string? correlationId)
    {
        ArgumentNullException.ThrowIfNull(listing);
        return listing.State == ListingState.Active
            ? Envelope(SnapshotRepublished, NormalPriority, listing.Id, listing.Version, listing.CountryCode, now, correlationId,
                new SnapshotData(ListingSnapshot.From(listing, property ?? throw new ArgumentNullException(nameof(property))), null))
            : Envelope(HiddenRepublished, VisibilityPriority, listing.Id, listing.Version, listing.CountryCode, now, correlationId, new VisibilityData(listing.Id, null));
    }

    private static OutboxMessage Envelope(string type, string priority, Guid aggregateId, long version, string country, DateTimeOffset occurredAt, string? correlationId, object data)
    {
        var id = Guid.CreateVersion7(occurredAt);
        var payload = JsonSerializer.Serialize(new
        {
            EventId = id,
            EventType = type,
            EventVersion = 1,
            OccurredAt = occurredAt,
            AggregateId = aggregateId,
            AggregateVersion = version,
            CorrelationId = correlationId,
            CountryCode = country,
            Priority = priority,
            Data = data,
        }, Json);
        return new OutboxMessage(id, type, 1, aggregateId, version, priority, payload, occurredAt);
    }
}
