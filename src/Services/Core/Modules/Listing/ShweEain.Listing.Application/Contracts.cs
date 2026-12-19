using System.ComponentModel.DataAnnotations;
using ShweEain.Listing.Domain;

namespace ShweEain.Listing.Application;

/// <summary>Listing lifecycle settings (configuration section <c>Listing</c>; AGREEMENT §7 defaults).</summary>
public sealed class ListingOptions
{
    public const string SectionName = "Listing";

    /// <summary>INV-05: days a publication or repost stays active.</summary>
    [Range(1, 365)]
    public int ValidityDays { get; set; } = 30;

    /// <summary>INV-04: hours before an active listing can be reposted again.</summary>
    [Range(0, 720)]
    public int RepostCooldownHours { get; set; } = 24;

    /// <summary>Listings expired per run of the expiry job.</summary>
    [Range(1, 10_000)]
    public int ExpiryBatchSize { get; set; } = 500;

    public ListingLifecycleSettings ToSettings() => new(TimeSpan.FromDays(ValidityDays), TimeSpan.FromHours(RepostCooldownHours));
}

/// <summary>Country facts the Listing module needs, from the Location module API.</summary>
public sealed record CountryInfo(string Code, string CurrencyCode, string TimeZoneId)
{
    /// <summary>The current date in the country (rules are in force by local date).</summary>
    public DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
    }
}

public sealed record PostalAddressInfo(string PostalCode, string? Block, string Street, string? Building, double Latitude, double Longitude);

/// <summary>What tenants may see about the advertiser of a listing (Phase 12): the type, an agent's declared CEA number, the badge.</summary>
public sealed record PublicAdvertiserInfo(AdvertiserType Type, string? CeaNumber, bool ContactVerified);

/// <summary>
/// Port to the advertiser data of the Profile module, implemented in Core.Api (ADR-0011); Listing does not know
/// Profile. Without that host (seed tool, tests) nothing is known: standing is null, so publishing is refused.
/// </summary>
public interface IAdvertiserDirectory
{
    /// <summary>The advertiser's standing for INV-01, INV-09 and INV-11; null when the user is not an advertiser.</summary>
    Task<AdvertiserStanding?> GetStandingAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>Null when the user is not (or no longer) an advertiser.</summary>
    Task<PublicAdvertiserInfo?> FindPublicAsync(Guid advertiserId, CancellationToken cancellationToken);
}

/// <summary>Used where no Profile module runs: every advertiser is unknown.</summary>
public sealed class UnknownAdvertiserDirectory : IAdvertiserDirectory
{
    public Task<AdvertiserStanding?> GetStandingAsync(Guid advertiserId, CancellationToken cancellationToken) => Task.FromResult<AdvertiserStanding?>(null);

    public Task<PublicAdvertiserInfo?> FindPublicAsync(Guid advertiserId, CancellationToken cancellationToken) => Task.FromResult<PublicAdvertiserInfo?>(null);
}

/// <summary>Port to the Location module (countries, postal lookup).</summary>
public interface ILocationDirectory
{
    Task<CountryInfo?> FindCountryAsync(string countryCode, CancellationToken cancellationToken);

    /// <summary>Returns <c>null</c> when the code is malformed or unknown for the country.</summary>
    Task<PostalAddressInfo?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken);
}

/// <summary>Port to the Reference module (approved rules in force, amenities).</summary>
public interface IListingReferenceData
{
    Task<ApplicableRules> FindRulesAsync(Property home, DateOnly onDate, CancellationToken cancellationToken);

    /// <summary>IDs advertisers may choose now (active amenities).</summary>
    Task<IReadOnlySet<int>> ActiveAmenityIdsAsync(CancellationToken cancellationToken);
}

/// <summary>A listing's version and whether search should show it (state Active), for search reconciliation.</summary>
public sealed record ListingVersion(Guid ListingId, long Version, bool Visible);

/// <summary>What <c>ListingService.RepublishAsync</c> wrote: events written, and listings skipped (draft, missing, no property).</summary>
public sealed record RepublishResult(int Written, int Skipped);

/// <summary>Persistence of the Listing aggregates. All calls share one unit of work (see <see cref="IListingUnitOfWork"/>).</summary>
public interface IListingRepository
{
    /// <summary>
    /// Listings other than drafts with an ID after <paramref name="after"/> and, when given, at most
    /// <paramref name="through"/>, in ID order (PostgreSQL uuid order).
    /// </summary>
    Task<IReadOnlyList<ListingVersion>> ListVersionsAsync(Guid? after, Guid? through, int limit, CancellationToken cancellationToken);

    /// <summary>One listing's version, or null when it does not exist or is a draft.</summary>
    Task<ListingVersion?> FindVersionAsync(Guid listingId, CancellationToken cancellationToken);

    /// <summary>With <paramref name="lockForUpdate"/>, the property row is locked until the transaction ends (INV-06).</summary>
    Task<Property?> FindPropertyAsync(Guid propertyId, bool lockForUpdate, CancellationToken cancellationToken);

    Task<Domain.Listing?> FindListingAsync(Guid listingId, CancellationToken cancellationToken);

    /// <summary>Occupancy of the other live listings of a property (INV-06).</summary>
    Task<IReadOnlyList<Occupancy>> OtherLiveOccupanciesAsync(Guid propertyId, Guid exceptListingId, CancellationToken cancellationToken);

    /// <summary>Whether another live listing exists for the same offer (INV-02).</summary>
    Task<bool> OtherLiveListingExistsAsync(string offerKey, Guid exceptListingId, CancellationToken cancellationToken);


    /// <summary>Whether any listing that is not archived or removed covers the room.</summary>
    Task<bool> RoomInUseAsync(Guid propertyId, Guid roomId, CancellationToken cancellationToken);

    /// <summary>Every listing of one advertiser with its state (account closure, FR-ACC-05).</summary>
    Task<IReadOnlyList<(Guid ListingId, ListingState State)>> ListByAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>IDs of active or paused listings whose validity has ended, oldest first.</summary>
    Task<IReadOnlyList<Guid>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    void Add(Property home);

    void Add(Domain.Listing listing);

    void Remove(Domain.Listing listing);

    void AddOutbox(OutboxMessage message);
}

/// <summary>Runs one command in a transaction and commits it. Write commands are not retried automatically: a lost
/// commit acknowledgement would otherwise repeat them (idempotency keys come with the write endpoints, K-31).</summary>
public interface IListingUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>An integration event row for <c>listing.outbox</c> (ADR-0005, DOMAIN_EVENTS.md §2).</summary>
public sealed record OutboxMessage(
    Guid Id,
    string EventType,
    int EventVersion,
    Guid AggregateId,
    long AggregateVersion,
    string Priority,
    string Payload,
    DateTimeOffset OccurredAt);
