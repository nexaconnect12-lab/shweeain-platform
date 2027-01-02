using System.Text.Json;

namespace ShweEain.Search.Application;

// Consumer-side copy of the listing event contract (DOMAIN_EVENTS.md §2 and §4 "as built"). Search does not reference
// the Listing module; a contract test in the integration tests feeds real Listing outbox payloads through this code.

public sealed record ListingEventEnvelope(
    Guid EventId,
    string EventType,
    int EventVersion,
    DateTimeOffset OccurredAt,
    Guid AggregateId,
    long AggregateVersion,
    string? CorrelationId,
    string CountryCode,
    string Priority,
    JsonElement Data);

public sealed record RoomContract(Guid RoomId, string RoomType, string BathroomType, string BedType, string Furnishing, int? MaxOccupancy);

public sealed record PointContract(double Latitude, double Longitude);

public sealed record PriceContract(decimal Amount, string Currency, string Basis, string Period);

public sealed record ListingSnapshotContract(
    Guid ListingId,
    Guid PropertyId,
    Guid AdvertiserId,
    string CountryCode,
    string State,
    PointContract Location,
    string PostalCode,
    string PropertyType,
    string FlatType,
    decimal? FloorAreaSqm,
    string OwnerStaying,
    int? OtherOccupants,
    string Arrangement,
    IReadOnlyList<RoomContract> Rooms,
    PriceContract Price,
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
    string? Couples = null);

internal sealed record SnapshotEventData(ListingSnapshotContract Snapshot, JsonElement? Extras);

/// <summary>One row of <c>search.room_listing_index</c>, as the projection computes it.</summary>
public sealed record ListingIndexDocument(
    Guid ListingId,
    Guid AdvertiserId,
    string CountryCode,
    string Currency,
    double Latitude,
    double Longitude,
    string PostalCode,
    string PropertyType,
    string FlatType,
    IReadOnlyList<string> RoomTypes,
    string Arrangement,
    IReadOnlyList<string> BathroomTypes,
    IReadOnlyList<string> Furnishings,
    IReadOnlyList<string> BedTypes,
    decimal PriceAmount,
    string PriceBasis,
    string PricePeriod,
    string DepositStatus,
    decimal? DepositAmount,
    bool DepositAmountDerived,
    string AgentFeeStatus,
    decimal? AgentFeeAmount,
    string UtilitiesStatus,
    decimal? EstMonthlyTotal,
    decimal? EstMoveInTotal,
    bool CostEstimateComplete,
    int? MaxOccupancy,
    int? CurrentOccupants,
    int? AvailableSpaces,
    string CookingPolicy,
    string SmokingPolicy,
    string VisitorPolicy,
    string PetPolicy,
    string OwnerStaying,
    DateOnly AvailableFrom,
    int? MinLeaseMonths,
    int? MaxLeaseMonths,
    IReadOnlyList<int> AmenityIds,
    string AdvertiserType,
    bool ContactVerified,
    bool IdentityVerified,
    int PhotoCount,
    double CompletenessScore,
    DateTimeOffset PublishedAt,
    DateTimeOffset ListedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? AvailabilityConfirmedAt,
    DateTimeOffset? RepostedAt,
    DateTimeOffset ExpiresAt,
    string? TitleMy,
    string? TitleEn,
    Guid? CoverPhotoId = null,
    IReadOnlyList<Guid>? PhotoIds = null,
    IReadOnlyList<string>? ContactChannels = null,
    string ForGender = "unknown",
    string Couples = "unknown");

public static class ListingIndexProjection
{
    private const string Unknown = "unknown";

    /// <summary>
    /// Builds the index row from a snapshot. Unknown stays unknown: an estimate with any unknown component is null and
    /// <c>CostEstimateComplete</c> is false. Advertiser type and verification come from Profile events (Phase 12); the
    /// photo count and cover come from the listing's own photo list (Phase 13; snapshots without one have no photos).
    /// </summary>
    /// <exception cref="InvalidListingEventException">The snapshot breaks the contract (e.g. an active listing without a publication time).</exception>
    public static ListingIndexDocument Build(ListingSnapshotContract s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.PublishedAt is not { } published || s.ExpiresAt is not { } expires || s.Rooms.Count == 0)
        {
            throw new InvalidListingEventException("An active listing snapshot needs publishedAt, expiresAt and at least one room.");
        }

        var price = s.Price.Amount;
        var (depositAmount, derived) = s.DepositStatus switch
        {
            "required" when s.DepositAmount is { } amount => ((decimal?)amount, false),
            "required" when s.DepositMonths is { } months => (decimal.Round(months * price, 2, MidpointRounding.AwayFromZero), true),
            _ => ((decimal?)null, false),
        };
        decimal? depositCost = s.DepositStatus == "none" ? 0m : depositAmount;
        decimal? feeCost = s.AgentFeeStatus switch
        {
            "none" => 0m,
            "required" => s.AgentFeeAmount,
            _ => null,
        };
        decimal? monthly = s.UtilitiesStatus switch
        {
            "included" => price,
            "separate" when s.UtilitiesAmount is { } utilities => price + utilities,
            _ => null,
        };
        decimal? moveIn = depositCost is { } d && feeCost is { } f ? price + d + f : null;

        return new ListingIndexDocument(
            s.ListingId,
            s.AdvertiserId,
            s.CountryCode,
            s.Price.Currency,
            s.Location.Latitude,
            s.Location.Longitude,
            s.PostalCode,
            s.PropertyType,
            s.FlatType,
            Distinct(s.Rooms.Select(r => r.RoomType)),
            s.Arrangement,
            Distinct(s.Rooms.Select(r => r.BathroomType)),
            Distinct(s.Rooms.Select(r => r.Furnishing)),
            Distinct(s.Rooms.Select(r => r.BedType)),
            price,
            s.Price.Basis,
            s.Price.Period,
            s.DepositStatus,
            depositAmount,
            derived,
            s.AgentFeeStatus,
            s.AgentFeeStatus == "required" ? s.AgentFeeAmount : null,
            s.UtilitiesStatus,
            monthly,
            moveIn,
            moveIn is not null,
            s.MaxOccupancy,
            s.CurrentOccupants,
            s.AvailableSpaces,
            s.CookingPolicy,
            s.SmokingPolicy,
            s.VisitorPolicy,
            s.PetPolicy,
            s.OwnerStaying,
            s.AvailableFrom,
            s.MinLeaseMonths,
            s.MaxLeaseMonths,
            s.AmenityIds.Distinct().Order().ToArray(),
            AdvertiserType: Unknown,
            ContactVerified: false,
            IdentityVerified: false,
            PhotoCount: s.PhotoIds?.Count ?? 0,
            Completeness(s, photoCount: s.PhotoIds?.Count ?? 0),
            published,
            s.RepostedAt is { } reposted && reposted > published ? reposted : published,
            s.UpdatedAt,
            s.AvailabilityConfirmedAt,
            s.RepostedAt,
            expires,
            s.TitleMy,
            s.TitleEn,
            s.PhotoIds is { Count: > 0 } photos ? photos[0] : null,
            s.PhotoIds ?? [],
            [.. (s.ContactChannels ?? []).Distinct().Order()],
            s.ForGender ?? Unknown,
            s.Couples ?? Unknown);
    }

    /// <summary>
    /// Completeness in [0, 1] (SEARCH_RANKING.md §2 C): 0.7 × share of optional structured facts that are known,
    /// 0.2 × photos (capped at 5), 0.1 × both languages present. Rounded to 4 decimals.
    /// </summary>
    public static double Completeness(ListingSnapshotContract s, int photoCount)
    {
        ArgumentNullException.ThrowIfNull(s);
        bool Known(string value) => value != Unknown;
        bool[] facts =
        [
            s.FloorAreaSqm is not null,
            Known(s.FlatType),
            Known(s.OwnerStaying),
            s.OtherOccupants is not null,
            s.DepositStatus == "none" || (s.DepositStatus == "required" && (s.DepositAmount ?? s.DepositMonths) is not null),
            s.AgentFeeStatus == "none" || (s.AgentFeeStatus == "required" && s.AgentFeeAmount is not null),
            s.UtilitiesStatus == "included" || (s.UtilitiesStatus == "separate" && s.UtilitiesAmount is not null),
            s.MaxOccupancy is not null,
            s.CurrentOccupants is not null,
            s.MinLeaseMonths is not null || s.MaxLeaseMonths is not null,
            Known(s.CookingPolicy),
            Known(s.SmokingPolicy),
            Known(s.VisitorPolicy),
            Known(s.PetPolicy),
            s.Rooms.All(r => Known(r.BathroomType)),
            s.Rooms.All(r => Known(r.BedType)),
            s.Rooms.All(r => Known(r.Furnishing)),
            s.Rooms.All(r => r.MaxOccupancy is not null),
        ];
        var share = facts.Count(f => f) / (double)facts.Length;
        var photos = Math.Min(photoCount, 5) / 5.0;
        var languages = string.IsNullOrWhiteSpace(s.TitleMy) || string.IsNullOrWhiteSpace(s.TitleEn) ? 0 : 1;
        return Math.Round((0.7 * share) + (0.2 * photos) + (0.1 * languages), 4);
    }

    private static string[] Distinct(IEnumerable<string> values) => values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
}

/// <summary>The message can never be processed (malformed or breaks the contract); it goes to the dead-letter queue.</summary>
public sealed class InvalidListingEventException : Exception
{
    public InvalidListingEventException()
    {
    }

    public InvalidListingEventException(string message)
        : base(message)
    {
    }

    public InvalidListingEventException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public enum IndexOutcome
{
    Applied,

    /// <summary>The event's version is not newer than what the index holds (duplicate or out of order).</summary>
    Stale,

    /// <summary>An event type the indexer does not handle.</summary>
    Ignored,
}

/// <summary>
/// Writes the read model. Each call is one transaction that checks the aggregate version against
/// <c>search.index_state</c>, so duplicates and late events never overwrite newer state or resurrect a hidden listing.
/// </summary>
public interface IListingIndexWriter
{
    Task<IndexOutcome> UpsertAsync(ListingIndexDocument document, long version, CancellationToken cancellationToken);

    Task<IndexOutcome> RemoveAsync(Guid listingId, long version, CancellationToken cancellationToken);
}

public sealed class ListingEventProcessor(IListingIndexWriter writer)
{
    public static readonly IReadOnlySet<string> SnapshotEvents = new HashSet<string>(StringComparer.Ordinal)
    {
        "listing.published", "listing.updated", "listing.price_changed", "listing.availability_changed",
        "listing.availability_confirmed", "listing.reposted", "listing.resumed",
        "listing.snapshot_republished", // reconciliation and rebuild (Phase 09)
    };

    public static readonly IReadOnlySet<string> VisibilityEvents = new HashSet<string>(StringComparer.Ordinal)
    {
        "listing.paused", "listing.marked_rented", "listing.expired", "listing.removed",
        "listing.held_for_review", // an edit waits for review (Phase 14)
        "listing.hidden_republished", // reconciliation (Phase 09)
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <exception cref="InvalidListingEventException">The message is malformed or breaks the contract.</exception>
    public async Task<IndexOutcome> HandleAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        ListingEventEnvelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ListingEventEnvelope>(body.Span, Json)
                ?? throw new InvalidListingEventException("Empty message.");
        }
        catch (JsonException ex)
        {
            throw new InvalidListingEventException("Malformed listing event envelope.", ex);
        }

        // DOMAIN_EVENTS.md §5.4: a version this consumer does not know is acknowledged and skipped, so producers can
        // publish a new version alongside the old one.
        if (envelope.EventVersion != 1)
        {
            return IndexOutcome.Ignored;
        }

        if (VisibilityEvents.Contains(envelope.EventType))
        {
            return await writer.RemoveAsync(envelope.AggregateId, envelope.AggregateVersion, cancellationToken).ConfigureAwait(false);
        }

        if (!SnapshotEvents.Contains(envelope.EventType))
        {
            return IndexOutcome.Ignored;
        }

        SnapshotEventData data;
        try
        {
            data = envelope.Data.Deserialize<SnapshotEventData>(Json) ?? throw new InvalidListingEventException("Missing data.");
        }
        catch (JsonException ex)
        {
            throw new InvalidListingEventException($"Malformed snapshot in {envelope.EventType}.", ex);
        }

        if (data.Snapshot.ListingId != envelope.AggregateId || data.Snapshot.CountryCode != envelope.CountryCode)
        {
            throw new InvalidListingEventException("The snapshot does not belong to the envelope's listing or country.");
        }

        SnapshotRules.Validate(data.Snapshot);

        // Snapshot events are raised only for active listings; anything else must not be searchable.
        return data.Snapshot.State == "active"
            ? await writer.UpsertAsync(ListingIndexProjection.Build(data.Snapshot), envelope.AggregateVersion, cancellationToken).ConfigureAwait(false)
            : await writer.RemoveAsync(envelope.AggregateId, envelope.AggregateVersion, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Values the read model accepts from an event. Events come from an internal broker but are not trusted blindly: a value
/// outside the contract dead-letters the message instead of being retried against database constraints.
/// </summary>
internal static class SnapshotRules
{
    private static readonly HashSet<string> Terms = new(StringComparer.Ordinal) { "unknown", "required", "none" };
    private static readonly HashSet<string> Utilities = new(StringComparer.Ordinal) { "unknown", "included", "separate" };

    public static void Validate(ListingSnapshotContract s)
    {
        var errors = new List<string>();
        void Check(bool ok, string field)
        {
            if (!ok)
            {
                errors.Add(field);
            }
        }

        static bool In(IReadOnlySet<string> set, string value, bool unknownAllowed = true) => set.Contains(value) || (unknownAllowed && value == "unknown");

        Check(SearchValues.PropertyTypes.Contains(s.PropertyType), "propertyType");
        Check(SearchValues.Arrangements.Contains(s.Arrangement), "arrangement");
        Check(SearchValues.PriceBases.Contains(s.Price.Basis), "price.basis");
        Check(s.Price.Period == "monthly", "price.period");
        Check(s.Price.Currency.Length == 3 && s.Price.Currency.All(char.IsAsciiLetterUpper), "price.currency");
        Check(s.Location.Latitude is >= -90 and <= 90 && s.Location.Longitude is >= -180 and <= 180, "location");
        Check(s.Rooms.Count is > 0 and <= 50, "rooms");
        Check(s.Rooms.All(r => SearchValues.RoomTypes.Contains(r.RoomType) && In(SearchValues.BathroomTypes, r.BathroomType) && In(SearchValues.BedTypes, r.BedType) && In(SearchValues.Furnishings, r.Furnishing)), "rooms[]");
        Check(Terms.Contains(s.DepositStatus) && Terms.Contains(s.AgentFeeStatus) && Utilities.Contains(s.UtilitiesStatus), "terms");
        Check(In(SearchValues.CookingPolicies, s.CookingPolicy) && In(SearchValues.HouseRulePolicies, s.SmokingPolicy) && In(SearchValues.HouseRulePolicies, s.VisitorPolicy) && In(SearchValues.HouseRulePolicies, s.PetPolicy) && In(SearchValues.YesNo, s.OwnerStaying) && In(SearchValues.OfferGenders, s.ForGender ?? "unknown") && In(SearchValues.YesNo, s.Couples ?? "unknown"), "houseRules");
        Check(new[] { s.Price.Amount, s.DepositAmount ?? 0, s.DepositMonths ?? 0, s.AgentFeeAmount ?? 0, s.UtilitiesAmount ?? 0 }.All(a => a is >= 0 and <= SearchFilterValidator.MaxAmount), "amounts");
        Check(new[] { s.MaxOccupancy, s.CurrentOccupants, s.AvailableSpaces, s.MinLeaseMonths, s.MaxLeaseMonths }.All(v => v is null or (>= 0 and <= 1000)), "counts");
        Check(s.AmenityIds.Count <= 100 && s.AmenityIds.All(a => a > 0), "amenityIds");
        Check((s.TitleMy?.Length ?? 0) <= 200 && (s.TitleEn?.Length ?? 0) <= 200, "title");
        Check(s.PostalCode.Length is > 0 and <= 20, "postalCode");
        if (errors.Count > 0)
        {
            throw new InvalidListingEventException("Snapshot values outside the contract: " + string.Join(", ", errors) + ".");
        }
    }
}