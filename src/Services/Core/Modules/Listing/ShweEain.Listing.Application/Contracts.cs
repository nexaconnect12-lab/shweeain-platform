using System.ComponentModel.DataAnnotations;
using ShweEain.Listing.Domain;

namespace ShweEain.Listing.Application;

/// <summary>Listing lifecycle settings (configuration section <c>Listing</c>; AGREEMENT §7 defaults).</summary>
public sealed class ListingOptions
{
    public const string SectionName = "Listing";

    /// <summary>INV-05: days a publication or repost stays active at least.</summary>
    [Range(1, 365)]
    public int ValidityDays { get; set; } = 30;

    /// <summary>INV-05: an ad stays online until this many days after its move-in date, when that is later than <see cref="ValidityDays"/>.</summary>
    [Range(0, 90)]
    public int DaysAfterMoveIn { get; set; } = 7;

    /// <summary>INV-05: the most days an ad stays online after one post or repost, whatever its move-in date.</summary>
    [Range(1, 365)]
    public int MaxValidityDays { get; set; } = 90;

    /// <summary>
    /// Days after which the advertiser is asked again whether the room is still available; they are also asked on the
    /// move-in date. 0 asks nobody and pauses nothing.
    /// </summary>
    [Range(0, 90)]
    public int AvailabilityCheckDays { get; set; } = 14;

    /// <summary>Days an advertiser has to answer before the ad is paused.</summary>
    [Range(1, 30)]
    public int AvailabilityAnswerDays { get; set; } = 7;

    /// <summary>No question on the move-in date when the advertiser posted or answered within this many days.</summary>
    [Range(0, 30)]
    public int AvailabilityCheckMinDays { get; set; } = 3;

    /// <summary>INV-04: hours before an active listing can be reposted again.</summary>
    [Range(0, 720)]
    public int RepostCooldownHours { get; set; } = 24;

    /// <summary>Listings expired per run of the expiry job.</summary>
    [Range(1, 10_000)]
    public int ExpiryBatchSize { get; set; } = 500;

    /// <summary>
    /// What happens on publish (Phase 13): <see cref="ListingReviewMode.Flagged"/> publishes at once unless an automatic
    /// check flags the listing; <see cref="ListingReviewMode.All"/> holds every new listing; <see cref="ListingReviewMode.None"/>
    /// never holds (flags are still recorded).
    /// </summary>
    public ListingReviewMode ReviewMode { get; set; } = ListingReviewMode.Flagged;

    /// <summary>Hold the advertiser's first listing for review in flagged mode.</summary>
    public bool ReviewFirstListing { get; set; } = true;

    /// <summary>Unpublished wizard drafts one advertiser may keep.</summary>
    [Range(1, 100)]
    public int MaxDrafts { get; set; } = 10;

    /// <summary>Drafts not saved for this many days are deleted by the maintenance job.</summary>
    [Range(1, 365)]
    public int DraftRetentionDays { get; set; } = 60;

    /// <summary>Photos per listing (at most <see cref="Domain.Listing.MaxPhotos"/>).</summary>
    [Range(1, Domain.Listing.MaxPhotos)]
    public int MaxPhotos { get; set; } = 12;

    /// <summary>Runs listing expiry and draft clean-up in this process.</summary>
    public bool MaintenanceEnabled { get; set; } = true;

    /// <summary>Minutes between maintenance runs.</summary>
    [Range(1, 1440)]
    public int MaintenanceIntervalMinutes { get; set; } = 15;

    /// <summary>FR-LST-07: days before expiry when the advertiser is reminded (My Ads now, push in Phase 16); 0 turns it off.</summary>
    [Range(0, 30)]
    public int ExpiryReminderDays { get; set; } = 3;

    /// <summary>Time zone of the days that view and share counts are grouped by, of "today" and of move-in dates.</summary>
    [Required]
    public string StatsTimeZone { get; set; } = "Asia/Singapore";

    /// <summary>Seconds between writes of the view and share counts collected in memory.</summary>
    [Range(1, 3600)]
    public int StatsFlushSeconds { get; set; } = 30;

    /// <summary>Listing-days held in memory between writes; further views are not counted until the next write.</summary>
    [Range(100, 1_000_000)]
    public int MaxPendingStats { get; set; } = 50_000;

    /// <summary>How far ahead a move-in date may be set on an edit or repost.</summary>
    [Range(30, 730)]
    public int AvailableFromMaxDaysAhead { get; set; } = 365;

    /// <summary>Listing-page views counted per client (IP address, IPv6 per /64) per minute; more are served but not counted.</summary>
    [Range(1, 1000)]
    public int ViewsPerClientPerMinute { get; set; } = 20;

    /// <summary>Anyone sees the number of views from this many on; fewer would make a new ad look unwanted.</summary>
    [Range(1, 1_000_000)]
    public int PublicViewsFrom { get; set; } = 10;

    /// <summary>Days daily counts are kept.</summary>
    [Range(31, 3650)]
    public int StatsRetentionDays { get; set; } = 400;

    /// <summary>A copy with some settings changed.</summary>
    public ListingOptions With(Action<ListingOptions> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var copy = (ListingOptions)MemberwiseClone();
        change(copy);
        return copy;
    }

    public ListingLifecycleSettings ToSettings() => new(TimeSpan.FromDays(ValidityDays), TimeSpan.FromHours(RepostCooldownHours))
    {
        AfterMoveIn = TimeSpan.FromDays(DaysAfterMoveIn),
        MaxValidity = TimeSpan.FromDays(MaxValidityDays),
        Zone = TimeZoneInfo.FindSystemTimeZoneById(StatsTimeZone),
    };

    /// <summary>Null when nobody is asked.</summary>
    public AvailabilityCheckSettings? AvailabilityCheck => AvailabilityCheckDays == 0
        ? null
        : new(TimeSpan.FromDays(AvailabilityCheckDays), TimeSpan.FromDays(AvailabilityAnswerDays), TimeSpan.FromDays(AvailabilityCheckMinDays));

    public TimeSpan ExpiryReminderWindow => TimeSpan.FromDays(ExpiryReminderDays);
}

public enum ListingReviewMode
{
    Flagged = 0,
    All = 1,
    None = 2,
}

/// <summary>A photo of the Media context as the Listing module needs it: its ID and the hash of the uploaded file.</summary>
public sealed record ListingPhotoInfo(Guid Id, string ContentHash);

/// <summary>
/// Port to the Media module, implemented in Core.Api (ADR-0011 pattern). Without that host no photo is known, so
/// drafts with photos cannot be published.
/// </summary>
public interface IListingMediaDirectory
{
    /// <summary>The photos among <paramref name="photoIds"/> that the user uploaded and that are ready; others are left out.</summary>
    Task<IReadOnlyList<ListingPhotoInfo>> FindOwnPhotosAsync(Guid ownerId, IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken);

    /// <summary>Whether another user uploaded a file with one of these content hashes (duplicate check, FR-LST-11).</summary>
    Task<bool> UploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> contentHashes, CancellationToken cancellationToken);
}

public sealed class NoListingMediaDirectory : IListingMediaDirectory
{
    public Task<IReadOnlyList<ListingPhotoInfo>> FindOwnPhotosAsync(Guid ownerId, IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ListingPhotoInfo>>([]);

    public Task<bool> UploadedByOthersAsync(Guid ownerId, IReadOnlyCollection<string> contentHashes, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>Encrypts unit numbers at rest (INV-10). The implementation owns the keys.</summary>
public interface IUnitNumberProtector
{
    byte[] Protect(string unitNumber);

    /// <summary>Null when the value cannot be decrypted (for example after a key was lost).</summary>
    string? Unprotect(byte[] protectedValue);
}

/// <summary>
/// A wizard draft (FR-LST-02): the advertiser's answers so far, saved as a JSON document. Not an aggregate: nothing is
/// checked for completeness until it is published, which creates the property and listing in one transaction.
/// </summary>
public sealed class ListingDraft
{
    private ListingDraft()
    {
        Data = "{}";
    }

    public Guid Id { get; private set; }

    public Guid AdvertiserId { get; private set; }

    public int Version { get; private set; }

    /// <summary>The draft document without the unit number (<see cref="DraftDocument"/>).</summary>
    public string Data { get; private set; }

    public byte[]? UnitNumberProtected { get; private set; }

    /// <summary>Photo IDs of the document, kept as a column so photo clean-up can see that a draft uses them.</summary>
    public Guid[] PhotoIds { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ListingDraft Create(Guid id, Guid advertiserId, DateTimeOffset now) =>
        new() { Id = id, AdvertiserId = advertiserId, Version = 0, CreatedAt = now, UpdatedAt = now };

    public void Save(string data, byte[]? unitNumber, IReadOnlyList<Guid> photoIds, DateTimeOffset now)
    {
        Data = data;
        UnitNumberProtected = unitNumber;
        PhotoIds = [.. photoIds];
        Version++;
        UpdatedAt = now;
    }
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

/// <summary>What tenants may see about the advertiser of a listing (Phase 12): the type, an agent's declared CEA number, and whether this listing offers a contact the advertiser confirmed (the badge, K-79).</summary>
public sealed record PublicAdvertiserInfo(AdvertiserType Type, string? CeaNumber, IReadOnlyList<string> Contacts)
{
    public bool ContactVerified => Contacts.Count > 0;
}

/// <summary>
/// Port to the advertiser data of the Profile module, implemented in Core.Api (ADR-0011); Listing does not know
/// Profile. Without that host (seed tool, tests) nothing is known: standing is null, so publishing is refused.
/// </summary>
public interface IAdvertiserDirectory
{
    /// <summary>The advertiser's standing for INV-01, INV-09 and INV-11; null when the user is not an advertiser.</summary>
    Task<AdvertiserStanding?> GetStandingAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>
    /// Null when the user is not (or no longer) an advertiser. <paramref name="offeredChannels"/> are the contact channels
    /// of the listing shown: only a confirmed contact among them earns the badge.
    /// </summary>
    Task<PublicAdvertiserInfo?> FindPublicAsync(Guid advertiserId, IReadOnlyCollection<string> offeredChannels, CancellationToken cancellationToken);
}

/// <summary>Used where no Profile module runs: every advertiser is unknown.</summary>
public sealed class UnknownAdvertiserDirectory : IAdvertiserDirectory
{
    public Task<AdvertiserStanding?> GetStandingAsync(Guid advertiserId, CancellationToken cancellationToken) => Task.FromResult<AdvertiserStanding?>(null);

    public Task<PublicAdvertiserInfo?> FindPublicAsync(Guid advertiserId, IReadOnlyCollection<string> offeredChannels, CancellationToken cancellationToken) => Task.FromResult<PublicAdvertiserInfo?>(null);
}

/// <summary>The town an address lies in.</summary>
public sealed record TownName(string? My, string? En, int AreaId);

/// <summary>Port to the Location module (countries, postal lookup).</summary>
public interface ILocationDirectory
{
    Task<CountryInfo?> FindCountryAsync(string countryCode, CancellationToken cancellationToken);

    /// <summary>Returns <c>null</c> when the code is malformed or unknown for the country.</summary>
    Task<PostalAddressInfo?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken);

    /// <summary>The town of a stored postal code; null when either is not known. Never asks the address service.</summary>
    Task<TownName?> FindTownAsync(string countryCode, string postalCode, CancellationToken cancellationToken);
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

public sealed record ClosedListingPhotos(Guid ListingId, IReadOnlyList<Guid> PhotoIds);

/// <summary>Knows offensive words (adapter in Core.Api, shared with chat and requests).</summary>
public interface IListingTextScreen
{
    bool IsOffensive(params string?[] texts);

    /// <summary>Whether a text seems to name a person (K-89).</summary>
    bool HasName(params string?[] texts);
}

/// <summary>For hosts in which nobody writes ads, such as the operator tool.</summary>
public sealed class NoTextScreen : IListingTextScreen
{
    public bool IsOffensive(params string?[] texts) => false;

    public bool HasName(params string?[] texts) => false;
}

/// <summary>
/// Which listings must be kept as evidence because a report case is about them (Admin context, adapter in Core.Api).
/// Without that host every listing counts as held, so nothing is erased by mistake.
/// </summary>
public interface IListingRetentionHolds
{
    Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken);
}

public sealed class HoldEveryListing : IListingRetentionHolds
{
    public Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(listingIds.ToHashSet());
}

/// <summary>What <c>ListingService.RepublishAsync</c> wrote: events written, and listings skipped (draft, missing, no property).</summary>
public sealed record RepublishResult(int Written, int Skipped);

/// <summary>Persistence of the Listing aggregates. All calls share one unit of work (see <see cref="IListingUnitOfWork"/>).</summary>
public interface IListingRepository
{
    /// <summary>
    /// Listings that went online for the first time, and listings marked as rented, per day in <paramref name="timeZone"/>
    /// (days without any are missing). Erased listings no longer count.
    /// </summary>
    Task<(IReadOnlyDictionary<DateOnly, int> Published, IReadOnlyDictionary<DateOnly, int> Rented)> CountPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken);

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

    Task<ListingDraft?> FindDraftAsync(Guid draftId, CancellationToken cancellationToken);

    /// <summary>The advertiser's drafts, most recently saved first.</summary>
    Task<IReadOnlyList<ListingDraft>> ListDraftsAsync(Guid advertiserId, CancellationToken cancellationToken);

    Task<int> CountDraftsAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>Deletes drafts last saved before <paramref name="cutoff"/>; returns how many.</summary>
    Task<int> DeleteDraftsSavedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    /// <summary>Deletes all drafts of one advertiser (account deletion); returns how many.</summary>
    Task<int> DeleteDraftsOfAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>Account deletion: erases the encrypted unit number of every property of the advertiser.</summary>
    Task<int> EraseUnitNumbersOfAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>
    /// Ended listings to erase, in ID order after <paramref name="after"/>: deleted by the advertiser and unchanged since
    /// <paramref name="deletedBefore"/>, or ended (rented, expired, archived, rejected, removed) and unchanged since
    /// <paramref name="endedBefore"/>.
    /// </summary>
    /// <summary>Marks the listings left after an account deletion (held by a report case) for erasure with their case.</summary>
    Task<int> MarkOwnerDeletedAsync(Guid advertiserId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListErasableAsync(DateTimeOffset deletedBefore, DateTimeOffset endedBefore, Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Erases ended listings with their history, counts and otherwise unused properties. Skips listings that are not ended
    /// or changed after <paramref name="unchangedSince"/>. Returns how many were erased.
    /// </summary>
    Task<int> EraseListingsAsync(IReadOnlyCollection<Guid> listingIds, DateTimeOffset unchangedSince, CancellationToken cancellationToken);

    /// <summary>Account deletion: the advertiser's properties that no listing uses any more.</summary>
    Task<int> DeleteUnusedPropertiesOfAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>Archived or removed listings that show any of the photos, with their photos.</summary>
    Task<IReadOnlyList<ClosedListingPhotos>> ClosedListingsWithPhotosAsync(IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken);

    void Add(ListingDraft draft);

    void Remove(ListingDraft draft);

    /// <summary>Listings in review, oldest first.</summary>
    Task<IReadOnlyList<Domain.Listing>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Ads for staff, newest first; no drafts and none its advertiser deleted.</summary>
    Task<IReadOnlyList<FoundAd>> SearchAsync(AdSearch search, int limit, CancellationToken cancellationToken);

    /// <summary>Whether the advertiser has ever had a listing published.</summary>
    Task<bool> HasPublishedAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether another advertiser has a live listing at the same postal code with the same arrangement and price
    /// (duplicate check, FR-LST-11).
    /// </summary>
    Task<bool> SimilarLiveListingOfOthersExistsAsync(Guid advertiserId, string countryCode, string postalCode, Arrangement arrangement, decimal priceAmount, CancellationToken cancellationToken);

    /// <summary>Whether an active, unexpired listing shows the photo.</summary>
    Task<bool> PhotoIsPublicAsync(Guid photoId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> PhotoIsUnderReviewAsync(Guid photoId, CancellationToken cancellationToken);

    /// <summary>Which of the photos a listing (other than archived or removed) or a draft uses.</summary>
    Task<IReadOnlySet<Guid>> PhotosInUseAsync(IReadOnlyCollection<Guid> photoIds, CancellationToken cancellationToken);

    /// <summary>IDs of active or paused listings whose validity has ended, oldest first.</summary>
    Task<IReadOnlyList<Guid>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>Active or paused listings expiring within <paramref name="window"/> whose reminder was not raised yet.</summary>
    Task<IReadOnlyList<Guid>> DueForExpiryReminderAsync(DateTimeOffset now, TimeSpan window, int limit, CancellationToken cancellationToken);

    /// <summary>Active listings whose advertiser should be asked now whether the room is still available, longest without a word first.</summary>
    Task<IReadOnlyList<Guid>> DueForAvailabilityCheckAsync(DateTimeOffset now, AvailabilityCheckSettings check, string timeZone, int limit, CancellationToken cancellationToken);

    /// <summary>Active listings that have not ended, whose advertiser was asked by <paramref name="askedBy"/> and has not answered.</summary>
    Task<IReadOnlyList<Guid>> UnansweredSinceAsync(DateTimeOffset askedBy, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>The advertiser's listings for My Ads (not drafts, not deleted), most recently changed first; not tracked.</summary>
    Task<IReadOnlyList<Domain.Listing>> ListOwnAsync(Guid advertiserId, int limit, CancellationToken cancellationToken);

    /// <summary>A listing's history, newest first.</summary>
    Task<IReadOnlyList<ListingHistoryEntry>> ListHistoryAsync(Guid listingId, int limit, CancellationToken cancellationToken);

    /// <summary>The advertiser's properties at one postal code (K-97: one home advertised in several listings).</summary>
    Task<IReadOnlyList<Property>> FindOwnPropertiesAtAsync(Guid advertiserId, string countryCode, string postalCode, CancellationToken cancellationToken);

    /// <summary>
    /// Serialises this transaction with others of the same advertiser that take the lock (a PostgreSQL advisory lock held
    /// until commit), so counted limits and property matching are not raced (K-103).
    /// </summary>
    Task LockAdvertiserAsync(Guid advertiserId, CancellationToken cancellationToken);

    /// <summary>Whether the listing is active and unexpired (share counting).</summary>
    Task<bool> IsActiveAsync(Guid listingId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Which of the listings are active and unexpired, in one query (Phase 15: requests linked to listings).</summary>
    Task<IReadOnlyList<Guid>> ActiveIdsAsync(IReadOnlyCollection<Guid> listingIds, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Adds view and share counts to the daily rows (created when missing).</summary>
    Task AddDailyStatsAsync(IReadOnlyCollection<DailyStatDelta> deltas, CancellationToken cancellationToken);

    /// <summary>One listing's daily counts from <paramref name="from"/> on, oldest first; days without views are missing.</summary>
    Task<IReadOnlyList<DailyStat>> ListDailyStatsAsync(Guid listingId, DateOnly from, CancellationToken cancellationToken);

    /// <summary>Views per listing from <paramref name="from"/> on; listings without views are missing.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ViewTotalsAsync(IReadOnlyCollection<Guid> listingIds, DateOnly from, CancellationToken cancellationToken);

    /// <summary>Deletes daily counts older than <paramref name="cutoff"/>; returns how many rows.</summary>
    Task<int> DeleteDailyStatsBeforeAsync(DateOnly cutoff, CancellationToken cancellationToken);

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
