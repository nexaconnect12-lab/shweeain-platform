using System.Globalization;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Npgsql;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;
using PublicPointGridMigration = ShweEain.Search.Infrastructure.Persistence.Migrations.PublicPointGrid;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Owner decision "round all listings" (K-33/K-42, THREAT_MODEL T-23/T-31): the read model stores only the approximate
/// public point (the centre of a fixed 150 m cell), so search can never tell apart two listings in one cell or narrow a
/// listing below its cell. Each test uses its own synthetic country.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchPublicPointTests(DatabaseFixture db)
{
    private const int Cell = 150;

    private static readonly DateOnly Opened = new(1999, 1, 1);

    /// <summary>Two buildings about 35 m apart in one cell (half a cell is 75 m), and that cell's centre.</summary>
    private static ((double Lat, double Lng) First, (double Lat, double Lng) Second, (double Latitude, double Longitude) Centre) OneCell()
    {
        var centre = PublicPointGrid.Snap(1.3301, 103.8301, Cell);
        return ((centre.Latitude + 0.00021, centre.Longitude - 0.00012), (centre.Latitude - 0.00009, centre.Longitude + 0.00017), centre);
    }

    private async Task<(double Latitude, double Longitude)> StoredPointAsync(Guid listingId) =>
        (await db.ScalarAsync<double>("admin", $"SELECT ST_Y(location::geometry) FROM search.room_listing_index WHERE listing_id = '{listingId}'"),
         await db.ScalarAsync<double>("admin", $"SELECT ST_X(location::geometry) FROM search.room_listing_index WHERE listing_id = '{listingId}'"));

    private static async Task<SearchResult> OkAsync(IHost host, SearchFilter filter, string? cursor = null, int? pageSize = 50)
    {
        var result = await SearchReadModelTests.SearchAsync(host, filter, cursor, pageSize);
        Assert.True(result.Outcome == SearchOutcome.Ok, string.Join("; ", result.Errors?.Select(e => $"{e.Key}: {string.Join(", ", e.Value)}") ?? []));
        return result;
    }

    [Fact]
    public async Task Two_listings_in_one_cell_are_indistinguishable_by_point_and_distance()
    {
        using var host = db.CreateSearchHost();
        const string C = "XG";
        const int Station = 970_001;
        var (first, second, centre) = OneCell();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>().UpsertStationAsync(C,
                new TransitStationContract(Station, "SYN-STN-XG", new NameContract("Grid Gate", null), new GeoContract(centre.Latitude + 0.006, centre.Longitude), Opened, null,
                    [new StationLineContract("XGL", "XG1", 1)]), 1, default);
        }

        var a = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Cell a") with { Location = new PointContract(first.Lat, first.Lng) });
        var b = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Cell b") with { Location = new PointContract(second.Lat, second.Lng) });
        await SearchReadModelTests.IndexAsync(host, a);
        await SearchReadModelTests.IndexAsync(host, b);

        // Both rows hold the cell centre, never their building point.
        Assert.Equal(centre, await StoredPointAsync(a.ListingId));
        Assert.Equal(centre, await StoredPointAsync(b.ListingId));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", string.Create(CultureInfo.InvariantCulture,
            $"SELECT count(*) FROM search.room_listing_index WHERE country_code = '{C}' AND (ST_Equals(location::geometry, ST_SetSRID(ST_MakePoint({first.Lng:R}, {first.Lat:R}), 4326)) OR ST_Equals(location::geometry, ST_SetSRID(ST_MakePoint({second.Lng:R}, {second.Lat:R}), 4326)))")));

        // The same stored station distance, the same shown distance, and nearest_mrt falls back to the listing ID.
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(DISTINCT distance_m) FROM search.listing_station_distance WHERE station_id = {Station} AND listing_id IN ('{a.ListingId}', '{b.ListingId}')"));
        var filter = new SearchFilter { Country = C, Location = new LocationFilter { Stations = [Station], MaxDistanceM = 1000 }, Sort = SearchValues.NearestMrt };
        var page = await OkAsync(host, filter);
        Assert.Equal(new[] { a.ListingId, b.ListingId }.Order(), page.Page!.Items.Select(i => i.ListingId));
        Assert.Single(page.Page.Items.Select(i => i.NearestStation!.DistanceM).Distinct());

        // What a map gets is that centre too, and nothing at all when the property may be one household's own home.
        Assert.All(page.Page.Items, i =>
        {
            Assert.Equal(centre.Latitude, i.ApproximateLocation!.Latitude, 9);
            Assert.Equal(centre.Longitude, i.ApproximateLocation.Longitude, 9);
        });
        foreach (var type in new[] { "landed", "shophouse", "other" })
        {
            await db.ExecuteAsync("admin", $"UPDATE search.room_listing_index SET property_type = '{type}' WHERE listing_id = '{a.ListingId}'");
            var house = await OkAsync(host, filter);
            Assert.Null(house.Page!.Items.Single(i => i.ListingId == a.ListingId).ApproximateLocation);
            Assert.NotNull(house.Page.Items.Single(i => i.ListingId == b.ListingId).ApproximateLocation);
        }

        await db.ExecuteAsync("admin", $"UPDATE search.room_listing_index SET property_type = 'condo' WHERE listing_id = '{a.ListingId}'");

        // Without a station filter (nearest station overall, best match) the same holds.
        var all = await OkAsync(host, new SearchFilter { Country = C });
        Assert.Single(all.Page!.Items.Select(i => i.NearestStation!.DistanceM).Distinct());
    }

    /// <summary>
    /// Ads of these types name only the town and show no position (ADR-0034, T-23). A map area would undo that: moving its
    /// edges until the ad disappears gives the square it is in (K-228). So a map area never finds them, whatever else is asked.
    /// </summary>
    [Theory]
    [InlineData("landed", "XM", false)]
    [InlineData("shophouse", "XN", false)]
    [InlineData("other", "XO", false)]
    [InlineData("hdb", "XQ", true)]
    public async Task A_map_area_finds_only_ads_that_show_their_position(string propertyType, string country, bool shown)
    {
        using var host = db.CreateSearchHost();
        var station = 970_100 + country[1];
        var (place, _, centre) = OneCell();
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>().UpsertStationAsync(country,
            new TransitStationContract(station, "SYN-STN-" + country, new NameContract("Map Gate", null), new GeoContract(centre.Latitude + 0.002, centre.Longitude), Opened, null,
                [new StationLineContract(country + "L", country + "1", 1)]), 1, default);
        var ad = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(country, "Home on a map") with
        {
            PropertyType = propertyType,
            FlatType = propertyType == "hdb" ? "four_room" : "not_applicable",
            Location = new PointContract(place.Lat, place.Lng),
        });
        await SearchReadModelTests.IndexAsync(host, ad);
        var service = scope.ServiceProvider.GetRequiredService<SearchService>();

        async Task ExpectAsync(SearchFilter filter, bool found, string reason)
        {
            var items = (await OkAsync(host, filter)).Page!.Items;
            Assert.True(items.Count == (found ? 1 : 0), $"{reason}: {items.Count} in the results");
            Assert.All(items, i => Assert.Equal(shown, i.ApproximateLocation is not null));
            var count = (await service.CountAsync(filter, default)).Count;
            Assert.True(count == (found ? 1 : 0), $"{reason}: counted {count}");
        }

        // The ad itself can be found, only not by a part of the map.
        await ExpectAsync(new SearchFilter { Country = country }, true, "no place");
        await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Stations = [station] } }, true, "station");

        var wide = new ViewportFilter { South = centre.Latitude - 0.02, West = centre.Longitude - 0.02, North = centre.Latitude + 0.02, East = centre.Longitude + 0.02 };
        await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Viewport = wide } }, shown, "map area");
        await ExpectAsync(new SearchFilter { Country = country, PropertyTypes = [propertyType], Location = new LocationFilter { Viewport = wide } }, shown, "map area and property type");
        foreach (var sort in new[] { SearchValues.BestMatch, SearchValues.NearestMrt })
        {
            await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Stations = [station], Viewport = wide }, Sort = sort }, shown, "map area and station, " + sort);
        }

        await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Point = new PointFilter { Lat = centre.Latitude, Lng = centre.Longitude, RadiusM = 500 }, Viewport = wide } }, shown, "map area and point");

        // Moving an edge over the centre of the square changes the answer only for an ad that shows its square anyway.
        await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Viewport = wide with { South = centre.Latitude - 0.0001 } } }, shown, "edge just below the centre");
        await ExpectAsync(new SearchFilter { Country = country, Location = new LocationFilter { Viewport = wide with { South = centre.Latitude + 0.0001 } } }, false, "edge just above the centre");
    }

    /// <summary>
    /// K-229: no search measures the distance to an ad that names only the town. A point and a postal code never find it, no
    /// answer gives a distance, no order or score depends on one, and a station finds it only within the one usual distance.
    /// </summary>
    [Theory]
    [InlineData("landed", "YA")]
    [InlineData("shophouse", "YB")]
    [InlineData("other", "YC")]
    public async Task No_search_measures_the_distance_to_an_ad_that_names_only_the_town(string propertyType, string country)
    {
        using var host = db.CreateSearchHost();
        var near = 971_000 + (country[1] * 10);
        int middle = near + 1, far = near + 2, area = near + 3, otherArea = near + 4;
        var centre = PublicPointGrid.Snap(1.3301, 103.8301, Cell);
        double North(double meters) => centre.Latitude + (meters / 110_574);
        await using var scope = host.Services.CreateAsyncScope();
        var writer = scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>();
        await writer.UpsertLineAsync(country, new TransitLineContract(near, country + "L", "mrt", "#009645", new NameContract("Line", null), 1), 1, default);
        foreach (var (id, meters) in new[] { (near, 600), (middle, -900), (far, 1400) })
        {
            await writer.UpsertStationAsync(country, new TransitStationContract(id, "SYN-STN-" + id, new NameContract("Gate " + id, null), new GeoContract(North(meters), centre.Longitude), Opened, null,
                [new StationLineContract(country + "L", country + (id % 10), 1)]), 1, default);
        }

        await writer.UpsertAreaAsync(country, new AreaContract(area, "SYN-AREA-" + area, "district", null, new NameContract("Town", null)), 1, default);
        await writer.UpsertAreaAsync(country, new AreaContract(otherArea, "SYN-AREA-" + otherArea, "district", null, new NameContract("Elsewhere", null)), 1, default);
        await writer.UpsertPostalPointAsync(country, new PostalPointContract("990501", new GeoContract(centre.Latitude, centre.Longitude), area), 1, default);

        // A flat and a house at the same place, and a second flat farther from the nearest station than both.
        ListingIndexDocument Ad(string type, double meters) => ListingIndexProjection.Build(SearchReadModelTests.Snapshot(country, "Room " + type) with
        {
            PropertyType = type,
            PostalCode = "990501",
            Location = new PointContract(North(meters), centre.Longitude),
        });
        var house = Ad(propertyType, 0);
        var flat = Ad("condo", 0);
        var farther = Ad("condo", -300);
        foreach (var ad in new[] { house, flat, farther })
        {
            await SearchReadModelTests.IndexAsync(host, ad);
        }

        var service = scope.ServiceProvider.GetRequiredService<SearchService>();
        async Task<IReadOnlyList<SearchItem>> FindAsync(LocationFilter? location, string? sort = null, params ListingIndexDocument[] expected)
        {
            var filter = new SearchFilter { Country = country, Location = location, Sort = sort };
            var items = (await OkAsync(host, filter)).Page!.Items;
            Assert.Equal(expected.Select(e => e.ListingId).Order(), items.Select(i => i.ListingId).Order());
            Assert.Equal(expected.Length, (await service.CountAsync(filter, default)).Count);

            // One at a time: the cursor neither loses nor repeats an ad, and the order is the same.
            var paged = new List<Guid>();
            string? cursor = null;
            do
            {
                var page = (await OkAsync(host, filter, cursor, 1)).Page!;
                paged.AddRange(page.Items.Select(i => i.ListingId));
                cursor = page.NextCursor;
            }
            while (cursor is not null);
            Assert.Equal(items.Select(i => i.ListingId), paged);

            foreach (var item in items.Where(i => i.ListingId == house.ListingId))
            {
                Assert.Null(item.DistanceFromPointM);
                Assert.Null(item.ApproximateLocation);
                Assert.Equal(near, item.NearestStation!.StationId); // its nearest of all, whichever was asked for
                Assert.Null(item.NearestStation.DistanceM);
                Assert.NotNull(item.NearestStation.Location);
            }

            return items;
        }

        // Point and postal code never find the house by themselves, at any radius.
        var point = new PointFilter { Lat = centre.Latitude, Lng = centre.Longitude, RadiusM = 5000 };
        await FindAsync(new LocationFilter { Point = point }, null, flat, farther);
        await FindAsync(new LocationFilter { Point = point }, SearchValues.NearestPoint, flat, farther);
        await FindAsync(new LocationFilter { PostalCode = "990501" }, null, flat, farther);

        // Together with a station or an area it is found by that alone.
        var byStation = await FindAsync(new LocationFilter { Point = point, Stations = [near] }, SearchValues.NearestPoint, flat, farther, house);
        Assert.Equal(house.ListingId, byStation[^1].ListingId);
        var byArea = await FindAsync(new LocationFilter { Point = point, Areas = [area] }, SearchValues.NearestPoint, flat, farther, house);
        Assert.Equal(house.ListingId, byArea[^1].ListingId);
        await FindAsync(new LocationFilter { PostalCode = "990501", Areas = [area] }, null, flat, farther, house);
        await FindAsync(new LocationFilter { PostalCode = "990501", Areas = [otherArea] }, null, flat, farther);

        // Town, no place, and the card of the one ad.
        await FindAsync(new LocationFilter { Areas = [area] }, null, flat, farther, house);
        await FindAsync(null, null, flat, farther, house);
        var lookup = scope.ServiceProvider.GetRequiredService<IListingLookup>();
        var card = (await lookup.FindAsync(house.ListingId, default))!.NearestStation!;
        Assert.Equal(near, card.StationId);
        Assert.Null(card.DistanceM);
        Assert.NotNull((await lookup.FindAsync(flat.ListingId, default))!.NearestStation!.DistanceM);

        // A station finds it within the usual 1,000 m or not at all: a shorter limit leaves it out, a longer one adds nothing.
        foreach (var sort in new[] { SearchValues.BestMatch, SearchValues.NearestMrt, SearchValues.Latest })
        {
            await FindAsync(new LocationFilter { Stations = [near], MaxDistanceM = 800 }, sort, flat);
            await FindAsync(new LocationFilter { Stations = [near] }, sort, flat, farther, house);
            await FindAsync(new LocationFilter { Stations = [near], MaxDistanceM = 2000 }, sort, flat, farther, house);
            await FindAsync(new LocationFilter { Stations = [middle], MaxDistanceM = 2000 }, sort, flat, farther, house);
            await FindAsync(new LocationFilter { Stations = [far], MaxDistanceM = 2000 }, sort, flat, farther);
            await FindAsync(new LocationFilter { Lines = [country + "L"], MaxDistanceM = 2000 }, sort, flat, farther, house);
            await FindAsync(new LocationFilter { Stations = [near], MaxDistanceM = 800, Areas = [otherArea] }, sort, flat);
            await FindAsync(new LocationFilter { Stations = [far], MaxDistanceM = 2000, Areas = [otherArea] }, sort, flat, farther);
            await FindAsync(new LocationFilter { Stations = [far], MaxDistanceM = 2000, Areas = [area] }, sort, flat, farther, house);
        }

        // "Nearest" puts it after the flat that is farther away, and the score is the same for a near and a far station.
        var nearest = await FindAsync(new LocationFilter { Stations = [near] }, SearchValues.NearestMrt, flat, farther, house);
        Assert.Equal([flat.ListingId, farther.ListingId, house.ListingId], nearest.Select(i => i.ListingId));
        var scores = new List<decimal?>();
        foreach (var location in new[] { new LocationFilter { Stations = [near] }, new LocationFilter { Stations = [middle] }, new LocationFilter { Areas = [area], Point = point }, new LocationFilter { Areas = [area] } })
        {
            scores.Add((await FindAsync(location, SearchValues.BestMatch, flat, farther, house)).Single(i => i.ListingId == house.ListingId).Score);
        }

        Assert.Single(scores.Distinct());
    }

    [Fact]
    public async Task A_point_search_cannot_narrow_below_the_cell()
    {
        using var host = db.CreateSearchHost();
        const string C = "XH";
        var (first, second, centre) = OneCell();
        var a = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Cell a") with { Location = new PointContract(first.Lat, first.Lng) });
        var b = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Cell b") with { Location = new PointContract(second.Lat, second.Lng) });
        await SearchReadModelTests.IndexAsync(host, a);
        await SearchReadModelTests.IndexAsync(host, b);

        // A circle smaller than the cell is refused (Search:Location:MinPointRadiusMeters defaults to the cell size).
        var small = await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Point = new PointFilter { Lat = first.Lat, Lng = first.Lng, RadiusM = Cell - 1 } } });
        Assert.Equal(SearchOutcome.InvalidFilter, small.Outcome);
        Assert.Contains("location.point.radiusM", small.Errors!.Keys);

        // Smallest circles swept around both buildings: every answer has both listings or neither, in the same order.
        var step = Cell / PublicPointGrid.MetersPerDegree / 2;
        var outcomes = new HashSet<string>();
        for (var i = -3; i <= 3; i++)
        {
            for (var j = -3; j <= 3; j++)
            {
                var point = new PointFilter { Lat = centre.Latitude + (i * step), Lng = centre.Longitude + (j * step), RadiusM = Cell };
                var ids = (await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Point = point } })).Page!.Items.Select(x => x.ListingId).ToList();
                Assert.True(ids.Count is 0 or 2, $"A circle at ({i}, {j}) separated the two listings.");
                outcomes.Add(string.Join(",", ids));
            }
        }

        Assert.Contains(string.Join(",", new[] { a.ListingId, b.ListingId }.Order()), outcomes);
        Assert.Contains(string.Empty, outcomes);
    }

    [Fact]
    public async Task Search_api_is_not_ready_while_its_minimum_point_radius_is_below_the_cell()
    {
        foreach (var (radius, expected) in new[] { ("100", HealthStatus.Unhealthy), ("150", HealthStatus.Healthy) })
        {
            using var host = db.CreateSearchHost(settings: new Dictionary<string, string?> { ["Search:Location:MinPointRadiusMeters"] = radius });
            var report = await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(r => r.Name == "search-public-point-grid");
            Assert.Equal(expected, report.Status);
        }

        // The migration recorded the grid the read model was built with.
        Assert.Equal("150", await db.ScalarAsync<string>("admin", "SELECT value FROM search.index_setting WHERE name = 'public_point_cell_meters'"));
    }

    [Fact]
    public async Task The_migration_snaps_older_rows_like_the_indexer_and_running_it_again_changes_nothing()
    {
        using var host = db.CreateSearchHost();
        const string C = "XJ";
        var (first, second, centre) = OneCell();
        var old = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Indexed before") with { Location = new PointContract(first.Lat, first.Lng) });
        var current = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Indexed now") with { Location = new PointContract(second.Lat, second.Lng) });
        await SearchReadModelTests.IndexAsync(host, old);
        await SearchReadModelTests.IndexAsync(host, current);
        var sql = string.Join("\n", new PublicPointGridMigration().UpOperations.OfType<SqlOperation>().Select(o => o.Sql));

        // In a transaction that is rolled back: the shared test database keeps its rows.
        await using var connection = new NpgsqlConnection(db.ConnectionString("shweeain_migrator", "shweeain_owner"));
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        async Task<(double Latitude, double Longitude)> PointAsync(Guid id)
        {
            await using var command = new NpgsqlCommand($"SELECT ST_Y(location::geometry), ST_X(location::geometry) FROM search.room_listing_index WHERE listing_id = '{id}'", connection, transaction);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            return (reader.GetDouble(0), reader.GetDouble(1));
        }

        async Task RunAsync(string text)
        {
            await using var command = new NpgsqlCommand(text, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        // A row as indexed before the rule: the exact building point.
        await RunAsync(string.Create(CultureInfo.InvariantCulture,
            $"UPDATE search.room_listing_index SET location = ST_SetSRID(ST_MakePoint({first.Lng:R}, {first.Lat:R}), 4326)::geography WHERE listing_id = '{old.ListingId}'"));
        Assert.NotEqual(centre, await PointAsync(old.ListingId));

        await RunAsync(sql);
        Assert.Equal(centre, await PointAsync(old.ListingId));     // the SQL gives the same cell centre as the indexer (C#)
        Assert.Equal(centre, await PointAsync(current.ListingId)); // an indexer-snapped row is unchanged
        await RunAsync(sql);
        Assert.Equal(centre, await PointAsync(old.ListingId));
        await using (var distances = new NpgsqlCommand($"SELECT count(*) FROM search.listing_station_distance d JOIN search.room_listing_index r USING (listing_id) WHERE r.country_code = '{C}'", connection, transaction))
        {
            Assert.Equal(0L, (long)(await distances.ExecuteScalarAsync())!); // no station in this country: none recomputed
        }

        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task A_changed_grid_resnaps_stored_points_once()
    {
        using var host = db.CreateSearchHost();
        const string C = "XK";
        var (first, _, centre) = OneCell();
        var listing = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Regrid") with { Location = new PointContract(first.Lat, first.Lng) });
        await SearchReadModelTests.IndexAsync(host, listing);
        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SearchDbContext>();

        // The re-snap touches every listing in the shared database: keep the originals and put them back exactly.
        await db.ExecuteAsync("admin", """
            CREATE TABLE public.regrid_points AS SELECT listing_id, location FROM search.room_listing_index;
            CREATE TABLE public.regrid_distances AS SELECT * FROM search.listing_station_distance;
            """);
        try
        {
            var moved = await ShweEain.Search.Infrastructure.PublicPointGridSetting.EnsureAsync(context, 300, 2000, TimeSpan.FromMinutes(1), default);
            Assert.True(moved >= 1);
            Assert.Equal(PublicPointGrid.Snap(centre.Latitude, centre.Longitude, 300), await StoredPointAsync(listing.ListingId));
            Assert.Equal("300", await db.ScalarAsync<string>("admin", "SELECT value FROM search.index_setting WHERE name = 'public_point_cell_meters'"));
            Assert.Null(await ShweEain.Search.Infrastructure.PublicPointGridSetting.EnsureAsync(context, 300, 2000, TimeSpan.FromMinutes(1), default));
        }
        finally
        {
            await db.ExecuteAsync("admin", $"""
                BEGIN;
                UPDATE search.room_listing_index r SET location = p.location FROM public.regrid_points p WHERE p.listing_id = r.listing_id;
                DELETE FROM search.listing_station_distance;
                INSERT INTO search.listing_station_distance SELECT * FROM public.regrid_distances;
                UPDATE search.index_setting SET value = '{Cell}' WHERE name = 'public_point_cell_meters';
                DROP TABLE public.regrid_points, public.regrid_distances;
                COMMIT;
                """);
        }

        Assert.Equal(centre, await StoredPointAsync(listing.ListingId));
    }
}
