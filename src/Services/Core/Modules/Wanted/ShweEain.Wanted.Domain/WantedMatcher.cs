namespace ShweEain.Wanted.Domain;

/// <summary>A station near a listing, with the lines it is on and the straight-line distance (MRT_SEARCH_DESIGN.md §2).</summary>
public sealed record StationDistance(int StationId, IReadOnlyList<string> LineCodes, int DistanceM);

/// <summary>
/// What matching needs to know about a live listing, as the search indexer sees it (Listing snapshot). Null means
/// unknown, never 0 or false. <paramref name="AreaIds"/> is the listing's area and every broader area it is in.
/// </summary>
public sealed record ListingFacts(
    Guid ListingId,
    string CountryCode,
    decimal Price,
    string Currency,
    PriceBasis Basis,
    Arrangement Arrangement,
    IReadOnlyList<RoomType> RoomTypes,
    PropertyType PropertyType,
    Cooking? Cooking,
    DepositTerms Deposit,
    decimal? DepositAmount,
    decimal? DepositMonths,
    int? AvailableSpaces,
    int? MaxOccupancy,
    DateOnly AvailableFrom,
    int? MinLeaseMonths,
    int? MaxLeaseMonths,
    IReadOnlyList<StationDistance> Stations,
    IReadOnlyList<int> AreaIds);

/// <summary>
/// Matches a request's criteria against one listing with the search filter's semantics, in reverse
/// (SEARCH_FILTER_SPECIFICATION.md; DOMAIN_MODEL.md §5): a listing fits a request exactly when a search with the
/// request's criteria would return it. In particular a listing whose value is unknown never fits a criterion that is set
/// (G-5); the one exception is unknown lease terms, which do not exclude (§3.6, Q-1). Prices are compared only on the
/// same basis and currency (§3.2).
/// </summary>
public static class WantedMatcher
{
    public static bool Matches(WantedCriteria criteria, ListingFacts listing, int defaultDistanceM)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(listing);
        return Location(criteria, listing, defaultDistanceM)
            && Price(criteria, listing)
            && Deposit(criteria, listing)
            && (criteria.RoomTypes.Count == 0 || listing.RoomTypes.Any(criteria.RoomTypes.Contains))
            && (criteria.Arrangements.Count == 0 || criteria.Arrangements.Contains(listing.Arrangement))
            && (criteria.PropertyTypes.Count == 0 || criteria.PropertyTypes.Contains(listing.PropertyType))
            && (criteria.Cooking.Count == 0 || (listing.Cooking is { } cooking && criteria.Cooking.Contains(cooking)))
            && Occupancy(criteria, listing)
            && listing.AvailableFrom <= criteria.MoveIn.AddDays(criteria.FlexibleDays)
            && Lease(criteria, listing);
    }

    /// <summary>§3.1: any station of the request, or any station on one of its lines, within the distance; or any of its areas (Q-6).</summary>
    private static bool Location(WantedCriteria criteria, ListingFacts listing, int defaultDistanceM)
    {
        if (!criteria.HasLocation)
        {
            return true;
        }

        if (listing.AreaIds.Any(criteria.AreaIds.Contains))
        {
            return true;
        }

        var limit = criteria.MaxDistanceM ?? defaultDistanceM;
        return listing.Stations.Any(s => s.DistanceM <= limit
            && (criteria.StationIds.Contains(s.StationId) || s.LineCodes.Any(l => criteria.LineCodes.Contains(l, StringComparer.Ordinal))));
    }

    private static bool Price(WantedCriteria criteria, ListingFacts listing) =>
        listing.Basis == criteria.Budget.Basis
        && string.Equals(listing.Currency, criteria.Budget.Currency, StringComparison.Ordinal)
        && listing.Price <= criteria.Budget.Max;

    /// <summary>§3.2: no deposit, or one within the limit (a deposit stated in months counts as months × price).</summary>
    private static bool Deposit(WantedCriteria criteria, ListingFacts listing)
    {
        if (criteria.MaxDeposit is not { } max)
        {
            return true;
        }

        return listing.Deposit switch
        {
            DepositTerms.None => true,
            DepositTerms.Required when listing.DepositAmount is { } amount => amount <= max,
            DepositTerms.Required when listing.DepositMonths is { } months => months * listing.Price <= max,
            _ => false,
        };
    }

    /// <summary>
    /// §3.4. A single person fits any offer (one place is what a listing offers), so the group filter applies from 2
    /// people, as the app's search sends it only for groups.
    /// </summary>
    private static bool Occupancy(WantedCriteria criteria, ListingFacts listing) =>
        (criteria.GroupSize < 2 || (listing.AvailableSpaces is { } spaces && spaces >= criteria.GroupSize))
        && (criteria.MaxSharing is not { } sharing || (listing.MaxOccupancy is { } occupancy && occupancy <= sharing));

    /// <summary>§3.6: the wanted length within the listing's minimum and maximum; unknown terms do not exclude.</summary>
    private static bool Lease(WantedCriteria criteria, ListingFacts listing) =>
        criteria.LeaseMonths is not { } months
        || ((listing.MinLeaseMonths is not { } min || min <= months) && (listing.MaxLeaseMonths is not { } maxLease || months <= maxLease));
}
