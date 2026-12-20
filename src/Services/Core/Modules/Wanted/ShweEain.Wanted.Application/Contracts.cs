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

    /// <summary>How long an ad is shown after it is published or reposted (agreement default 30 days).</summary>
    [Range(1, 365)] public int ValidityDays { get; set; } = 30;

    [Range(0, 720)] public int RepostCooldownHours { get; set; } = 24;

    public WantedReviewMode ReviewMode { get; set; } = WantedReviewMode.Flagged;

    /// <summary>Ads one person may have open (waiting for review, live or paused) at once.</summary>
    [Range(1, 50)] public int MaxOpenAds { get; set; } = 3;

    [Range(100, 5000)] public int MaxDescriptionLength { get; set; } = 1500;

    [Range(1, 20)] public int MaxStations { get; set; } = 10;

    [Range(0, 10)] public int MaxLines { get; set; } = 3;

    /// <summary>The farthest move-in date a request may name, in days from today.</summary>
    [Range(30, 730)] public int MoveInMaxDaysAhead { get; set; } = 365;

    /// <summary>Walking distance when a request names stations but no distance (the search default).</summary>
    [Range(100, 2000)] public int DefaultStationDistanceMeters { get; set; } = 1000;

    /// <summary>The distances a request may choose (the search's options).</summary>
    [MinLength(1)] public int[] DistanceOptionsMeters { get; set; } = [250, 500, 800, 1000, 1500, 2000];

    [Range(5, 50)] public int BrowsePageSize { get; set; } = 20;

    /// <summary>Most recent requests looked at when matching one listing (K-114: matching scans, it is not indexed).</summary>
    [Range(50, 5000)] public int MatchScanLimit { get; set; } = 500;

    [Range(5, 100)] public int MatchResultLimit { get; set; } = 50;

    /// <summary>Radius for the stations near a listing when matching (the largest request distance).</summary>
    [Range(500, 5000)] public int MatchStationRadiusMeters { get; set; } = 2000;

    [Range(1, 100)] public int MatchStationLimit { get; set; } = 40;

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

    public WantedSettings Settings => new(TimeSpan.FromDays(ValidityDays), TimeSpan.FromHours(RepostCooldownHours), ReviewMode);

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

/// <summary>The content screen of listing text (contact details, links, unit numbers), shared through Core.Api.</summary>
public interface IWantedContentScreen
{
    IReadOnlySet<WantedReviewReason> Scan(params string?[] texts);
}

/// <summary>Listings, owned by the Listing context (adapter in Core.Api, ADR-0011).</summary>
public interface IWantedListingDirectory
{
    /// <summary>One of the owner's own live listings with the stations near it; null when not theirs or not live.</summary>
    Task<ListingFacts?> GetOwnLiveListingAsync(Guid ownerId, Guid listingId, CancellationToken cancellationToken);

    Task<bool> IsOwnLiveListingAsync(Guid ownerId, Guid listingId, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> LiveListingIdsAsync(IReadOnlyCollection<Guid> listingIds, CancellationToken cancellationToken);
}

/// <summary>Stations and lines, owned by the Location context.</summary>
public interface IWantedLocationDirectory
{
    /// <summary>The open stations among the IDs (unknown or closed ones are left out).</summary>
    Task<IReadOnlyList<StationInfo>> GetOpenStationsAsync(IReadOnlyCollection<int> stationIds, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> GetLineCodesAsync(CancellationToken cancellationToken);
}

/// <summary>Account standing, owned by the Profile context.</summary>
public interface IWantedMemberDirectory
{
    /// <summary>True while the person's account deletion is pending (nothing new is shown, as for listings: INV-11).</summary>
    Task<bool> IsClosingAccountAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Lifestyle options, owned by the Reference context.</summary>
public interface IWantedLifestyleCatalog
{
    Task<IReadOnlyList<LifestyleItem>> GetAsync(CancellationToken cancellationToken);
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

    /// <summary>Visible demand ads of others whose budget is on the listing's basis and covers its price, freshest first.</summary>
    Task<IReadOnlyList<WantedAd>> MatchCandidatesAsync(string countryCode, Guid exceptOwnerId, PriceBasis basis, string currency, decimal price, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<WantedAd>> ListPendingReviewAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<WantedAd>> DueForExpiryAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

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

/// <summary>The request's criteria with station names.</summary>
public sealed record CriteriaView(WantedCriteria Criteria, IReadOnlyList<StationView> Stations);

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
    int RepostCount);

public sealed record WantedEdited(MyWantedView Ad, bool HeldForReview);

public sealed record WantedPage(IReadOnlyList<WantedView> Items, DateTimeOffset? NextFreshAt, Guid? NextId);

/// <summary>The input of a new or edited ad, before validation against other contexts.</summary>
public sealed record WantedInput(WantedKind Kind, WantedContent Content);
