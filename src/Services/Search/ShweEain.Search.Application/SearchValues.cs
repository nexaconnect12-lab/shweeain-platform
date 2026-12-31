namespace ShweEain.Search.Application;

/// <summary>
/// Values a filter may select (snake_case, as in listing events). <c>unknown</c> is never selectable (G-5), so a
/// listing with an unknown value cannot match. A contract test checks these sets against the Listing module's enums.
/// </summary>
public static class SearchValues
{
    public static readonly IReadOnlySet<string> PropertyTypes = Set("hdb", "condo", "apartment", "landed", "shophouse", "other");
    public static readonly IReadOnlySet<string> RoomTypes = Set("master", "common", "junior", "study", "studio", "utility", "other");
    public static readonly IReadOnlySet<string> Arrangements = Set("whole_room", "shared_room", "bed_space", "entire_property");
    public static readonly IReadOnlySet<string> PriceBases = Set("per_person", "per_bed", "per_room", "per_property");
    public static readonly IReadOnlySet<string> BathroomTypes = Set("attached", "shared");
    public static readonly IReadOnlySet<string> Furnishings = Set("full", "partial", "none");
    public static readonly IReadOnlySet<string> BedTypes = Set("single", "super_single", "queen", "king", "bunk", "none");
    public static readonly IReadOnlySet<string> CookingPolicies = Set("full", "light", "none");
    public static readonly IReadOnlySet<string> HouseRulePolicies = Set("allowed", "restricted", "not_allowed");
    public static readonly IReadOnlySet<string> YesNo = Set("yes", "no");

    /// <summary>What an ad can say. A searcher picks one of <see cref="SearcherGenders"/>; an ad for both fits either.</summary>
    public static readonly IReadOnlySet<string> OfferGenders = Set("male", "female", ForBoth);
    public static readonly IReadOnlySet<string> SearcherGenders = Set("male", "female");
    public const string ForBoth = "both";

    public static readonly IReadOnlySet<string> AdvertiserTypes = Set("owner", "authorised_tenant", "agent");

    public const string BestMatch = "best_match";
    public const string PriceAsc = "price_asc";
    public const string PriceDesc = "price_desc";
    public const string LowestMoveIn = "lowest_move_in";
    public const string NearestMrt = "nearest_mrt";

    /// <summary>Nearest to <c>location.point</c> first.</summary>
    public const string NearestPoint = "nearest_point";
    public const string Latest = "latest";
    public const string RecentlyUpdated = "recently_updated";
    public const string EarliestAvailable = "earliest_available";
    public const string FewestOccupants = "fewest_occupants";
    public const string RecentlyConfirmed = "recently_confirmed";

    public static readonly IReadOnlySet<string> Sorts = Set(BestMatch, PriceAsc, PriceDesc, LowestMoveIn, NearestMrt, NearestPoint, Latest, RecentlyUpdated, EarliestAvailable, FewestOccupants, RecentlyConfirmed);

    private static HashSet<string> Set(params string[] values) => new(values, StringComparer.Ordinal);
}
