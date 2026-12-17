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

    /// <summary>Minimum <c>word_similarity</c> for a trigram keyword match (§3.9).</summary>
    [Range(0.05, 1.0)] public double KeywordSimilarity { get; set; } = 0.4;

    /// <summary>Server-side limit for one search or count query (THREAT_MODEL T-28); a timeout returns 503.</summary>
    [Range(100, 60_000)] public int StatementTimeoutMilliseconds { get; set; } = 3000;

    /// <summary>Requests per minute per client IP for search, and separately for count (THREAT_MODEL T-28).</summary>
    [Range(1, 100_000)] public int SearchRequestsPerMinute { get; set; } = 120;

    [Range(1, 100_000)] public int CountRequestsPerMinute { get; set; } = 60;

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
