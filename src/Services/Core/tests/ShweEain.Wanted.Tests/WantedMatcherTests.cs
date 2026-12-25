using ShweEain.Wanted.Domain;

namespace ShweEain.Wanted.Tests;

/// <summary>The filter specification's semantics, applied from a request to one listing (SEARCH_FILTER_SPECIFICATION.md §3).</summary>
public sealed class WantedMatcherTests
{
    private const int DefaultDistance = 1000;

    private static WantedCriteria Request(
        int[]? stations = null, string[]? lines = null, int? distance = null, decimal budget = 900, PriceBasis basis = PriceBasis.PerPerson,
        decimal? maxDeposit = null, RoomType[]? rooms = null, Arrangement[]? arrangements = null, PropertyType[]? types = null, Cooking[]? cooking = null,
        int groupSize = 1, int? maxSharing = null, int flexibleDays = 0, int? lease = null, int[]? areas = null) =>
        WantedCriteria.Create(stations ?? [], lines ?? [], distance, Budget.Create(budget, "SGD", basis), maxDeposit, rooms, arrangements, types, cooking,
            groupSize, maxSharing, new DateOnly(2027, 2, 1), flexibleDays, lease, areaIds: areas);

    private static ListingFacts Listing(
        decimal price = 850, PriceBasis basis = PriceBasis.PerPerson, string currency = "SGD", Cooking? cooking = Cooking.Light,
        DepositTerms deposit = DepositTerms.Required, decimal? depositAmount = 850, decimal? depositMonths = null, int? spaces = 1, int? occupancy = 2,
        DateOnly? from = null, int? minLease = 6, int? maxLease = 12, StationDistance[]? stations = null, int[]? areas = null) =>
        new(Guid.NewGuid(), "SG", price, currency, basis, Arrangement.WholeRoom, [RoomType.Common], PropertyType.Hdb, cooking, deposit, depositAmount, depositMonths,
            spaces, occupancy, from ?? new DateOnly(2027, 1, 20), minLease, maxLease, stations ?? [new StationDistance(101, ["EW"], 600), new StationDistance(202, ["NS", "CC"], 1400)], areas ?? []);

    private static bool Matches(WantedCriteria c, ListingFacts l) => WantedMatcher.Matches(c, l, DefaultDistance);

    [Fact]
    public void An_area_or_a_station_is_enough()
    {
        // 12 is the listing's town and 1 the region it is in.
        Assert.True(Matches(Request(areas: [12]), Listing(areas: [12, 1])));
        Assert.True(Matches(Request(areas: [1]), Listing(areas: [12, 1])));
        Assert.False(Matches(Request(areas: [13]), Listing(areas: [12, 1])));
        Assert.False(Matches(Request(areas: [12]), Listing())); // the listing's area is unknown
        Assert.True(Matches(Request(stations: [999], areas: [12]), Listing(areas: [12])));
        Assert.True(Matches(Request(stations: [101], areas: [13]), Listing(areas: [12])));
        Assert.False(Matches(Request(stations: [999], areas: [13]), Listing(areas: [12])));
    }

    [Fact]
    public void An_open_request_matches_on_price_and_date()
    {
        Assert.True(Matches(Request(), Listing()));
        Assert.False(Matches(Request(budget: 800), Listing()));
        Assert.False(Matches(Request(), Listing(from: new DateOnly(2027, 2, 5))));
        Assert.True(Matches(Request(flexibleDays: 7), Listing(from: new DateOnly(2027, 2, 5))));
    }

    [Fact]
    public void Prices_are_compared_only_on_the_same_basis_and_currency()
    {
        Assert.False(Matches(Request(), Listing(basis: PriceBasis.PerRoom)));
        Assert.False(Matches(Request(), Listing(currency: "MYR")));
    }

    [Fact]
    public void Stations_and_lines_use_the_distance_or_the_default()
    {
        Assert.True(Matches(Request(stations: [101], distance: 800), Listing()));
        Assert.False(Matches(Request(stations: [101], distance: 500), Listing()));
        Assert.False(Matches(Request(stations: [202]), Listing()));
        Assert.True(Matches(Request(stations: [202], distance: 1500), Listing()));
        Assert.True(Matches(Request(lines: ["EW"]), Listing()));
        Assert.False(Matches(Request(lines: ["CC"]), Listing()));
        Assert.False(Matches(Request(stations: [101]), Listing(stations: [])));
    }

    [Fact]
    public void Deposit_limit_accepts_none_or_within_and_excludes_unknown()
    {
        Assert.True(Matches(Request(maxDeposit: 900), Listing()));
        Assert.False(Matches(Request(maxDeposit: 800), Listing()));
        Assert.True(Matches(Request(maxDeposit: 0), Listing(deposit: DepositTerms.None, depositAmount: null)));
        Assert.True(Matches(Request(maxDeposit: 1700), Listing(depositAmount: null, depositMonths: 2)));
        Assert.False(Matches(Request(maxDeposit: 1600), Listing(depositAmount: null, depositMonths: 2)));
        Assert.False(Matches(Request(maxDeposit: 5000), Listing(deposit: DepositTerms.Unknown, depositAmount: null)));
        Assert.True(Matches(Request(), Listing(deposit: DepositTerms.Unknown, depositAmount: null)));
    }

    [Fact]
    public void Sets_use_overlap_or_membership_and_unknown_cooking_never_matches()
    {
        Assert.True(Matches(Request(rooms: [RoomType.Common, RoomType.Master]), Listing()));
        Assert.False(Matches(Request(rooms: [RoomType.Master]), Listing()));
        Assert.False(Matches(Request(arrangements: [Arrangement.SharedRoom]), Listing()));
        Assert.True(Matches(Request(types: [PropertyType.Hdb]), Listing()));
        Assert.False(Matches(Request(types: [PropertyType.Condo]), Listing()));
        Assert.True(Matches(Request(cooking: [Cooking.Light]), Listing()));
        Assert.False(Matches(Request(cooking: [Cooking.Full]), Listing()));
        Assert.False(Matches(Request(cooking: [Cooking.Light]), Listing(cooking: null)));
    }

    [Fact]
    public void Group_size_needs_enough_spaces_and_max_sharing_a_known_small_household()
    {
        Assert.True(Matches(Request(), Listing(spaces: null)));
        Assert.False(Matches(Request(groupSize: 2), Listing(spaces: 1)));
        Assert.True(Matches(Request(groupSize: 2), Listing(spaces: 2)));
        Assert.False(Matches(Request(groupSize: 2), Listing(spaces: null)));
        Assert.True(Matches(Request(maxSharing: 2), Listing()));
        Assert.False(Matches(Request(maxSharing: 1), Listing()));
        Assert.False(Matches(Request(maxSharing: 4), Listing(occupancy: null)));
    }

    [Fact]
    public void Lease_fits_the_terms_and_unknown_terms_do_not_exclude()
    {
        Assert.True(Matches(Request(lease: 6), Listing()));
        Assert.False(Matches(Request(lease: 3), Listing()));
        Assert.False(Matches(Request(lease: 24), Listing()));
        Assert.True(Matches(Request(lease: 3), Listing(minLease: null, maxLease: null)));
    }
}
