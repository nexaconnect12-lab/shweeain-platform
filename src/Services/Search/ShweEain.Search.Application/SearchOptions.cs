using System.ComponentModel.DataAnnotations;

namespace ShweEain.Search.Application;

public sealed class SearchOptions
{
    public const string SectionName = "Search";

    [Required, RegularExpression("^[A-Z]{2}$")] public string DefaultCountryCode { get; set; } = string.Empty;

    [Range(1, 50)] public int DefaultPageSize { get; set; } = 20;

    [Range(1, 200)] public int MaxPageSize { get; set; } = 50;

    [Range(1, 50)] public int MaxRequiredAmenities { get; set; } = 20;

    [Range(10, 500)] public int MaxKeywordLength { get; set; } = 100;

    /// <summary>Minimum <c>strict_word_similarity</c> for a trigram keyword match (§3.9).</summary>
    [Range(0.05, 1.0)] public double KeywordSimilarity { get; set; } = 0.5;

    /// <summary>Server-side limit for one search or count query (THREAT_MODEL T-28); a timeout returns 503.</summary>
    [Range(100, 60_000)] public int StatementTimeoutMilliseconds { get; set; } = 3000;

    /// <summary>Requests per minute per client IP for search, and separately for count (THREAT_MODEL T-28).</summary>
    [Range(1, 100_000)] public int SearchRequestsPerMinute { get; set; } = 120;

    [Range(1, 100_000)] public int CountRequestsPerMinute { get; set; } = 60;

    /// <summary>Listings per sitemap file. The website writes each listing once per language (two URLs), and the sitemap
    /// protocol allows at most 50,000 URLs per file, so at most 25,000.</summary>
    [Range(100, 25_000)] public int SitemapPageSize { get; set; } = 10_000;

    /// <summary>Sitemap pages per minute and client IP, and how long one is reused (K-87); 0 seconds disables the reuse.</summary>
    [Range(1, 100_000)] public int SitemapRequestsPerMinute { get; set; } = 20;

    [Range(0, 3600)] public int SitemapCacheSeconds { get; set; } = 300;

    /// <summary>Seconds a result count is reused for the same filter (SEARCH_PERFORMANCE_PLAN §4); 0 disables.</summary>
    [Range(0, 300)] public int CountCacheSeconds { get; set; } = 30;

    /// <summary>Upper bound of cached entries (counts, station suggestions, line lists) per Search API instance.</summary>
    [Range(100, 1_000_000)] public int CacheMaxEntries { get; set; } = 10_000;

    /// <summary>Location limits (SEARCH_FILTER_SPECIFICATION.md §3.1, §4).</summary>
    public LocationSearchOptions Location { get; set; } = new();

    /// <summary>A cursor older than this gets 409 <c>search.stale_cursor</c>: its fixed reference time would hide changes.</summary>
    [Range(1, 1440)] public int CursorMaxAgeMinutes { get; set; } = 60;

    /// <summary>
    /// HMAC key for page cursors, base64, at least 32 bytes. Secret: user-secrets or environment only. When empty in
    /// Development or Testing, a random key per process is used (cursors then break on restart).
    /// </summary>
    public string? CursorSigningKey { get; set; }

    public RankingOptions Ranking { get; set; } = new();
}

/// <summary>Best-match weights (SEARCH_RANKING.md §2), computed at query time (owner decision, Phase 07).</summary>
public sealed class RankingOptions
{
    [Range(0, 1)] public double FreshnessWeight { get; set; } = 0.35;
    [Range(0, 1)] public double ProximityWeight { get; set; } = 0.25;
    [Range(0, 1)] public double CompletenessWeight { get; set; } = 0.20;
    [Range(0, 1)] public double TrustWeight { get; set; } = 0.10;
    [Range(0.5, 90)] public double FreshnessHalfLifeDays { get; set; } = 7;
    [Range(1, 365)] public double StaleDays { get; set; } = 21;
    [Range(0, 1)] public double StaleFreshnessCap { get; set; } = 0.1;
}

public sealed class LocationSearchOptions
{
    [Range(1, 200)] public int MaxStations { get; set; } = 30;

    [Range(1, 50)] public int MaxLines { get; set; } = 10;

    [Range(1, 100)] public int MaxAreas { get; set; } = 20;

    /// <summary>
    /// Allowed <c>maxDistanceM</c> values; default 250, 500, 800, 1000, 1500, 2000 (nullable because the configuration
    /// binder appends to array defaults). None may exceed <see cref="MaxStationDistanceMeters"/>, which must not exceed
    /// <c>SearchIndexer:StationDistanceMeters</c>.
    /// </summary>
    public int[]? DistanceOptionsMeters { get; set; }

    public IReadOnlyList<int> DistanceOptions => DistanceOptionsMeters is { Length: > 0 } configured ? configured : [250, 500, 800, 1000, 1500, 2000];

    /// <summary>Used when stations or lines are given without <c>maxDistanceM</c>.</summary>
    [Range(100, 5000)] public int DefaultStationDistanceMeters { get; set; } = 1000;

    /// <summary>"Any distance" and the nearest station shown without a station filter: up to this distance.</summary>
    [Range(250, 5000)] public int MaxStationDistanceMeters { get; set; } = 2000;

    [Range(100, 5000)] public int PostalCodeRadiusMeters { get; set; } = 1000;

    /// <summary>Smallest point circle; at least the public point cell size (SearchIndexer:PublicPointCellMeters, readiness check), K-42.</summary>
    [Range(10, 5000)] public int MinPointRadiusMeters { get; set; } = 150;

    [Range(100, 50_000)] public int MaxPointRadiusMeters { get; set; } = 5000;

    /// <summary>The distance to a searched point is shown, and sorted, in steps of this size (T-31).</summary>
    [Range(50, 1000)] public int PointDistanceStepMeters { get; set; } = 100;

    /// <summary>
    /// Smallest map viewport, in degrees of latitude and of longitude. Stops narrowing a viewport down to one listing's
    /// stored point (THREAT_MODEL T-31).
    /// </summary>
    [Range(0.001, 1.0)] public double MinViewportSpanDegrees { get; set; } = 0.005;

    /// <summary>Shown station distances are rounded to this step (T-31: exact metres allow trilateration).</summary>
    [Range(1, 500)] public int DistanceDisplayStepMeters { get; set; } = 50;

    /// <summary>The proximity term of best match is rounded to this step before scoring (T-31).</summary>
    [Range(0.01, 0.5)] public double ProximityStep { get; set; } = 0.1;

    /// <summary>Largest map viewport, in degrees of latitude and of longitude.</summary>
    [Range(0.01, 10.0)] public double MaxViewportSpanDegrees { get; set; } = 0.5;

    /// <summary>Station autocomplete: minimum trigram word similarity for a fuzzy name match (after code and name prefixes).</summary>
    [Range(0.1, 1.0)] public double StationNameSimilarity { get; set; } = 0.6;

    /// <summary>Local time zone for station opening and closing dates.</summary>
    [Required] public string TimeZoneId { get; set; } = "Asia/Singapore";

    /// <summary>Seconds station suggestions and the line list are reused (K-43); 0 disables.</summary>
    [Range(0, 3600)] public int StationSuggestionCacheSeconds { get; set; } = 300;
}
