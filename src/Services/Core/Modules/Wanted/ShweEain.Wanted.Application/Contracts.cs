using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Application;

/// <summary>Settings of the Wanted module (configuration section <c>Wanted</c>).</summary>
public sealed class WantedOptions
{
    public const string SectionName = "Wanted";

    [Required, RegularExpression("^[A-Z]{2}$")] public string CountryCode { get; set; } = "SG";

    [Required, RegularExpression("^[A-Z]{3}$")] public string Currency { get; set; } = "SGD";

    /// <summary>The country's time zone, for "today" (move-in dates).</summary>
    [Required] public string TimeZone { get; set; } = "Asia/Singapore";

    /// <summary>How long an ad is shown at least after it is published or reposted (agreement default 30 days).</summary>
    [Range(1, 365)] public int ValidityDays { get; set; } = 30;

    /// <summary>An ad stays online until this many days after its move-in date, when that is later than <see cref="ValidityDays"/>.</summary>
    [Range(0, 90)] public int DaysAfterMoveIn { get; set; } = 7;

    /// <summary>The most days an ad stays online after one post or repost, whatever its move-in date.</summary>
    [Range(1, 365)] public int MaxValidityDays { get; set; } = 90;

    [Range(0, 720)] public int RepostCooldownHours { get; set; } = 24;

    public WantedReviewMode ReviewMode { get; set; } = WantedReviewMode.Flagged;

    /// <summary>Ads one person may have open (waiting for review, live or paused) at once.</summary>
    [Range(1, 50)] public int MaxOpenAds { get; set; } = 3;

    [Range(100, 5000)] public int MaxDescriptionLength { get; set; } = 1500;

    [Range(1, 20)] public int MaxStations { get; set; } = 10;

    [Range(0, 10)] public int MaxLines { get; set; } = 3;

    /// <summary>Regions and towns in one request (the app's limit is the same).</summary>
    [Range(1, WantedCriteria.MaxAreas)] public int MaxAreas { get; set; } = 5;

    /// <summary>Amenities a request may wish for (the app's limit is the same).</summary>
    [Range(1, WantedCriteria.MaxPreferredAmenities)] public int MaxAmenities { get; set; } = 10;

    /// <summary>The farthest move-in date a request may name, in days from today.</summary>
    [Range(30, 730)] public int MoveInMaxDaysAhead { get; set; } = 365;

    /// <summary>Walking distance when a request names stations but no distance (the search default).</summary>
    [Range(100, 2000)] public int DefaultStationDistanceMeters { get; set; } = 1000;

    /// <summary>The distances a request may choose (the search's options).</summary>
    [MinLength(1)] public int[] DistanceOptionsMeters { get; set; } = [250, 500, 800, 1000, 1500, 2000];

    [Range(5, 50)] public int BrowsePageSize { get; set; } = 20;

    /// <summary>Requests one batch read may ask for (the Search service's matches for a listing, ADR-0016).</summary>
    [Range(1, 200)] public int BatchLimit { get; set; } = 50;

    public bool MaintenanceEnabled { get; set; } = true;

    [Range(10, 86_400)] public int MaintenanceIntervalSeconds { get; set; } = 600;

    [Range(1, 10_000)] public int ExpiryBatchSize { get; set; } = 500;

    /// <summary>
    /// Words that send an ad's text to a moderator because they name a protected attribute (C-12, T-15; Phase 15
    /// security review M3). Latin terms match whole words, ignoring case; other scripts match anywhere. Flagging is
    /// not refusal: the moderator decides. Myanmar terms are added after the native-speaker and legal reviews (D-20,
    /// C-12). Replace the whole list in configuration to change it.
    /// </summary>
    public string[] ReviewTerms { get; set; } =
    [
        "race", "racial", "ethnic", "ethnicity", "nationality", "religion", "religious", "gender", "sex",
        "chinese", "malay", "malays", "indian", "indians", "eurasian", "caucasian", "filipino", "filipinos", "prc",
        "christian", "christians", "muslim", "muslims", "buddhist", "buddhists", "hindu", "hindus", "catholic",
        "male", "males", "female", "females", "ladies", "gentlemen", "girls", "boys", "men only", "women only",
        "years old", "age",
    ];

    private Regex? reviewTermPattern;

    /// <summary>The compiled <see cref="ReviewTerms"/>; null when the list is empty.</summary>
    public Regex? ReviewTermPattern => reviewTermPattern ??= BuildPattern(ReviewTerms);

    /// <summary>A copy with some settings changed; it shares the compiled <see cref="ReviewTermPattern"/>.</summary>
    public WantedOptions With(Action<WantedOptions> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        _ = ReviewTermPattern;
        var copy = (WantedOptions)MemberwiseClone();
        change(copy);
        return copy;
    }

    public WantedSettings Settings => new(TimeSpan.FromDays(ValidityDays), TimeSpan.FromHours(RepostCooldownHours), ReviewMode)
    {
        AfterMoveIn = TimeSpan.FromDays(DaysAfterMoveIn),
        MaxValidity = TimeSpan.FromDays(MaxValidityDays),
        Zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone),
    };

    private static Regex? BuildPattern(IEnumerable<string> terms)
    {
        var parts = terms.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(t => t.All(char.IsAscii) ? $@"\b{Regex.Escape(t)}\b" : Regex.Escape(t))
            .ToList();
        return parts.Count == 0
            ? null
            : new Regex(string.Join('|', parts), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    }
}

/// <summary>A station a request names, with its names for display.</summary>
public sealed record StationInfo(int StationId, string NameEn, string? NameMy, IReadOnlyList<string> LineCodes);

public sealed record LifestyleItem(string Key, string NameEn, string? NameMy, bool IsActive);

/// <summary>The content screen of listing text (contact details, links, unit numbers, offensive words), shared through Core.Api.</summary>
public interface IWantedContentScreen
{
    IReadOnlySet<WantedReviewReason> Scan(params string?[] texts);
}

/// <summary>Listings, owned by the Listing context (adapter in Core.Api, ADR-0011).</summary>
public interface IWantedListingDirectory
{
    Task<bool> IsOwnLiveListingAsync(Guid ownerId, Guid listingId, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> LiveListingIdsAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken);
}

/// <summary>An area; <paramref name="Offered"/> is false for postal districts, which people do not choose.</summary>
public sealed record AreaInfo(int AreaId, string NameEn, string? NameMy, bool Offered);

/// <summary>Stations, lines and areas, owned by the Location context.</summary>
public interface IWantedLocationDirectory
{
    /// <summary>The open stations among the IDs (unknown or closed ones are left out).</summary>
    Task<IReadOnlyList<StationInfo>> GetOpenStationsAsync(IReadOnlyCollection<int> stationIds, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> GetLineCodesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AreaInfo>> GetAreasAsync(CancellationToken cancellationToken);
}

/// <summary>Account standing, owned by the Profile context.</summary>
public interface IWantedMemberDirectory
{
    /// <summary>True while the person's account deletion is pending (nothing new is shown, as for listings: INV-11).</summary>
    Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Which ads must be kept as evidence because a report case is about them (Admin context, adapter in Core.Api).</summary>
public interface IWantedRetentionHolds
{
    Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> adIds, CancellationToken cancellationToken);
}

/// <summary>Lifestyle options, owned by the Reference context.</summary>
public interface IWantedLifestyleCatalog
{
    Task<IReadOnlyList<LifestyleItem>> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Amenities, owned by the Reference context.</summary>
public interface IWantedAmenityCatalog
{
    /// <summary>The amenities that are offered now (hidden ones are left out).</summary>
    Task<IReadOnlySet<int>> ActiveIdsAsync(CancellationToken cancellationToken);
}

/// <summary>Browse filters. Empty means any.</summary>
public sealed record WantedBrowseQuery(
    IReadOnlyList<WantedKind> Kinds,
    IReadOnlyList<int> StationIds,
    PriceBasis? Basis,
    decimal? MinBudget,
    DateTimeOffset? CursorFreshAt,
    Guid? CursorId,
    int Limit);

/// <summary>Persistence of Wanted ads (schema <c>wanted</c>).</summary>
public interface IWantedRepository
{
    /// <summary>Ads that went online for the first time, per day in <paramref name="timeZone"/>; erased ones no longer count.</summary>
    Task<IReadOnlyDictionary<DateOnly, int>> CountPublishedPerDayAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken);

    void Add(WantedAd ad);

    void Remove(WantedAd ad);

    /// <summary>A tracked ad (deleted ones too), or null.</summary>
    Task<WantedAd?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The owner's ads that are not deleted, newest first.</summary>
    Task<IReadOnlyList<WantedAd>> ListByOwnerAsync(Guid ownerId, int limit, CancellationToken cancellationToken);

    /// <summary>Every ad of the owner, deleted ones too (account deletion).</summary>
    Task<IReadOnlyList<WantedAd>> ListAllByOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    Task<int> CountOpenAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Visible ads, freshest first, after the cursor.</summary>
    Task<IReadOnlyList<WantedAd>> BrowseAsync(string countryCode, WantedBrowseQuery query, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The visible ads among <paramref name="ids"/>.</summary>
    Task<IReadOnlyList<WantedAd>> ListVisibleAsync(string countryCode, IReadOnlyCollection<Guid> ids, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ads for staff, newest first; none its owner deleted.</summary>
    Task<IReadOnlyList<WantedAd>> SearchAsync(WantedSearch search, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<WantedAd>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<WantedAd>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Ads to erase, in ID order after <paramref name="after"/>: deleted and unchanged since <paramref name="deletedBefore"/>,
    /// or ended (found, expired, archived, rejected) and unchanged since <paramref name="endedBefore"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListErasableAsync(DateTimeOffset deletedBefore, DateTimeOffset endedBefore, Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>Erases those of the ads that still match the same rule; returns how many.</summary>
    Task<int> EraseAsync(IReadOnlyCollection<Guid> ids, DateTimeOffset deletedBefore, DateTimeOffset endedBefore, CancellationToken cancellationToken);

    /// <summary>Serialises the owner's writes in this transaction (the open-ads limit cannot be raced).</summary>
    Task LockOwnerAsync(Guid ownerId, CancellationToken cancellationToken);
}

/// <summary>Runs work in one transaction and saves it; a version conflict raises <c>wanted.concurrent_change</c>.</summary>
public interface IWantedUnitOfWork
{
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>A station as shown on an ad.</summary>
public sealed record StationView(int StationId, string NameEn, string? NameMy, IReadOnlyList<string> LineCodes);

/// <summary>The request's criteria with station and area names.</summary>
public sealed record CriteriaView(WantedCriteria Criteria, IReadOnlyList<StationView> Stations, IReadOnlyList<AreaInfo> Areas);

/// <summary>Who to message about a request (Phase 17); server-side only.</summary>
public sealed record WantedMessageTarget(Guid OwnerId, bool OffersChat);

/// <summary>An ad as other signed-in users see it: no owner ID, name or contact values.</summary>
public sealed record WantedView(
    Guid Id,
    WantedKind Kind,
    CriteriaView? Criteria,
    Guid? LinkedListingId,
    Lifestyle Lifestyle,
    string? DescriptionMy,
    string? DescriptionEn,
    IReadOnlyList<ContactChannel> ContactChannels,
    DateTimeOffset? FreshAt,
    bool Mine);

/// <summary>An ad as its owner sees it in My requests.</summary>
public sealed record MyWantedView(
    WantedView Ad,
    WantedState State,
    long Version,
    IReadOnlySet<WantedReviewReason> ReviewReasons,
    IReadOnlyList<WantedCommand> Commands,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RepostAvailableAt,
    int RepostCount,
    DateTimeOffset? RemovedAt = null);

/// <summary>
/// What staff look for among all ads, newest first: a state (none: active or paused), words in the text, or the ID of
/// an ad (then in any state) or of its owner. <paramref name="Before"/> is the last ID of the previous page.
/// </summary>
public sealed record WantedSearch(WantedState? State, string? Text, Guid? Id, Guid? Before);

public sealed record FoundWantedAd(Guid OwnerId, MyWantedView Ad);

public sealed record WantedEdited(MyWantedView Ad, bool HeldForReview);

public sealed record WantedPage(IReadOnlyList<WantedView> Items, DateTimeOffset? NextFreshAt, Guid? NextId);

/// <summary>The input of a new or edited ad, before validation against other contexts.</summary>
public sealed record WantedInput(WantedKind Kind, WantedContent Content);
