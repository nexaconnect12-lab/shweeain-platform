using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShweEain.Search.Application;

// SearchFilter v1 (SEARCH_FILTER_SPECIFICATION.md §2). Absent, null and empty lists mean "not applied" (G-1).
// Unknown JSON fields are rejected (SearchJson.Options), so a typo never silently widens a search.

public sealed record SearchFilter
{
    public int? FilterVersion { get; init; }
    public string? Country { get; init; }
    public LocationFilter? Location { get; init; }
    public PriceFilter? Price { get; init; }
    public decimal? MaxDeposit { get; init; }
    public bool? NoDeposit { get; init; }
    public bool? NoAgentFee { get; init; }
    public bool? UtilitiesIncluded { get; init; }
    public decimal? MaxMoveInTotal { get; init; }
    public IReadOnlyList<string>? RoomTypes { get; init; }
    public IReadOnlyList<string>? Arrangements { get; init; }
    public IReadOnlyList<string>? PropertyTypes { get; init; }
    public IReadOnlyList<string>? BathroomTypes { get; init; }
    public IReadOnlyList<string>? Furnishing { get; init; }
    public IReadOnlyList<string>? BedTypes { get; init; }
    public int? GroupSize { get; init; }
    public int? MaxSharing { get; init; }
    public IReadOnlyList<string>? Cooking { get; init; }
    public IReadOnlyList<string>? Smoking { get; init; }
    public IReadOnlyList<string>? Visitors { get; init; }
    public IReadOnlyList<string>? Pets { get; init; }
    public string? OwnerStaying { get; init; }

    /// <summary>Whom the room must be open to: <c>male</c> or <c>female</c>. Ads for both fit either; ads that do not say never fit.</summary>
    public string? ForGender { get; init; }

    /// <summary>Only ads that say couples are welcome; ads that do not say never fit.</summary>
    public bool? CouplesWelcome { get; init; }
    public AvailabilityFilter? Availability { get; init; }
    public int? RecentlyConfirmedDays { get; init; }
    public IReadOnlyList<int>? RequiredAmenities { get; init; }
    public IReadOnlyList<string>? AdvertiserTypes { get; init; }
    public bool? ContactVerified { get; init; }
    public bool? HasPhotos { get; init; }
    public string? Keywords { get; init; }
    public bool? ExcludeViewed { get; init; }
    public string? Sort { get; init; }

    /// <summary>
    /// The signed-in caller (Keycloak <c>sub</c>), set by Search.Api from the validated token and never read from JSON.
    /// Listings of advertisers this user blocked are left out (K-40). Not part of the cursor hash or the count cache key.
    /// </summary>
    [JsonIgnore]
    public Guid? ViewerId { get; init; }
}

public sealed record PriceFilter
{
    public string? Basis { get; init; }
    public decimal? Min { get; init; }
    public decimal? Max { get; init; }
}

public sealed record AvailabilityFilter
{
    public DateOnly? MoveIn { get; init; }
    public int? FlexibleDays { get; init; }
    public int? LeaseMonths { get; init; }
}

/// <summary>Location inputs (§3.1). Parsed and type-checked now; served from Phase 08.</summary>
public sealed record LocationFilter
{
    public IReadOnlyList<int>? Stations { get; init; }
    public IReadOnlyList<string>? Lines { get; init; }
    public int? MaxDistanceM { get; init; }
    public IReadOnlyList<int>? Areas { get; init; }
    public string? PostalCode { get; init; }
    public PointFilter? Point { get; init; }
    public ViewportFilter? Viewport { get; init; }
}

public sealed record PointFilter
{
    public double? Lat { get; init; }
    public double? Lng { get; init; }
    public int? RadiusM { get; init; }

    /// <summary>The postal code the point was taken from: only a name for it, kept with a saved search. It selects nothing.</summary>
    public string? PostalCode { get; init; }
}

public sealed record ViewportFilter
{
    public double? South { get; init; }
    public double? West { get; init; }
    public double? North { get; init; }
    public double? East { get; init; }
}

public static class SearchJson
{
    /// <summary>camelCase, unknown members rejected, prices accepted as numbers or strings (§9 last paragraph).</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };
}
