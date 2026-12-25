using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure;

namespace ShweEain.Search.Tests;

/// <summary>The prefilter may only drop a filter the search SQL would not match either; when in doubt it keeps it.</summary>
public sealed class MatchPrefilterTests
{
    private const int DefaultDistance = 1000;

    private static readonly MatchPrefilter Prefilter = new(
        [
            new PrefilterListing("SG", "per_room", 800, new Dictionary<int, int> { [1] = 400, [2] = 1500 }),
            new PrefilterListing("SG", "per_person", 500, new Dictionary<int, int>()),
        ],
        new Dictionary<string, int[]> { ["RDL"] = [1, 7], ["BLL"] = [8, 9] },
        DefaultDistance);

    private static bool Keeps(LocationFilter? location = null, PriceFilter? price = null, string country = "SG") =>
        Prefilter.CouldMatch(new SearchFilter { Country = country, Location = location, Price = price });

    [Fact]
    public void Price_and_country_must_fit_one_listing()
    {
        Assert.True(Keeps());
        Assert.False(Keeps(country: "TH"));
        Assert.True(Keeps(price: new PriceFilter { Basis = "per_room", Min = 800, Max = 800 }));
        Assert.False(Keeps(price: new PriceFilter { Basis = "per_room", Max = 799 }));
        Assert.False(Keeps(price: new PriceFilter { Basis = "per_room", Min = 801 }));
        Assert.False(Keeps(price: new PriceFilter { Basis = "per_bed" }));
        Assert.True(Keeps(price: new PriceFilter { Max = 1 })); // no basis: the SQL ignores the amounts too
    }

    [Fact]
    public void Stations_and_lines_must_be_within_the_distance()
    {
        Assert.True(Keeps(new LocationFilter { Stations = [1], MaxDistanceM = 400 }));
        Assert.False(Keeps(new LocationFilter { Stations = [1], MaxDistanceM = 250 }));
        Assert.False(Keeps(new LocationFilter { Stations = [2] })); // 1500 m, default 1000 m
        Assert.True(Keeps(new LocationFilter { Stations = [2], MaxDistanceM = 1500 }));
        Assert.True(Keeps(new LocationFilter { Lines = ["RDL"] }));
        Assert.False(Keeps(new LocationFilter { Lines = ["BLL"] }));
        Assert.False(Keeps(new LocationFilter { Lines = ["GONE"] }));
        Assert.True(Keeps(new LocationFilter { Stations = [9], Lines = ["RDL"] }));

        // Price and station must fit the same listing.
        Assert.False(Keeps(new LocationFilter { Stations = [1] }, new PriceFilter { Basis = "per_person" }));
    }

    [Fact]
    public void Other_places_keep_the_filter_because_they_can_add_listings()
    {
        Assert.True(Keeps(new LocationFilter { Stations = [9], Areas = [5] }));
        Assert.True(Keeps(new LocationFilter { Stations = [9], PostalCode = "560123" }));
        Assert.True(Keeps(new LocationFilter { Stations = [9], Point = new PointFilter { Lat = 1.3, Lng = 103.8, RadiusM = 500 } }));
        Assert.True(Keeps(new LocationFilter { Areas = [5] }));
        Assert.False(Keeps(new LocationFilter { Stations = [9], Viewport = new ViewportFilter { South = 1, West = 103, North = 2, East = 104 } })); // a viewport only narrows
    }
}
