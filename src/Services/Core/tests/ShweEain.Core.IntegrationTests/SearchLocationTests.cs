using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Phase 08 location search against the real read model: MRT_SEARCH_DESIGN.md §7 test cases and the OR/AND rules of
/// SEARCH_FILTER_SPECIFICATION.md §3.1. Each test uses its own synthetic country and its own station/area ID range.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchLocationTests(DatabaseFixture db)
{
    private static readonly DateOnly Opened = new(1999, 1, 1);

    private static async Task<IndexOutcome> WriteAsync(IHost host, Func<ILocationIndexWriter, Task<IndexOutcome>> write)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await write(scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>());
    }

    private static TransitStationContract Station(int id, string name, (double Lat, double Lng) at, DateOnly? opened = null, DateOnly? closed = null, params (string Line, string Code)[] lines) =>
        new(id, $"SYN-STN-{id}", new NameContract(name, null), new GeoContract(at.Lat, at.Lng), opened ?? Opened, closed,
            [.. lines.Select((l, i) => new StationLineContract(l.Line, l.Code, i + 1))]);

    /// <summary>The point <paramref name="meters"/> from (lat, lng) towards <paramref name="azimuthDegrees"/>, computed by PostGIS.</summary>
    private async Task<(double Lat, double Lng)> ProjectAsync(double lat, double lng, double meters, double azimuthDegrees)
    {
        var point = string.Create(CultureInfo.InvariantCulture, $"ST_Project('SRID=4326;POINT({lng} {lat})'::geography, {meters}, radians({azimuthDegrees}))::geometry");
        return (await db.ScalarAsync<double>("admin", $"SELECT ST_Y({point})"), await db.ScalarAsync<double>("admin", $"SELECT ST_X({point})"));
    }

    private static async Task<SearchResult> OkAsync(IHost host, SearchFilter filter)
    {
        var result = await SearchReadModelTests.SearchAsync(host, filter, pageSize: 50);
        Assert.True(result.Outcome == SearchOutcome.Ok, string.Join("; ", result.Errors?.Select(e => $"{e.Key}: {string.Join(", ", e.Value)}") ?? []));
        return result;
    }

    [Fact]
    public async Task Station_and_line_filters_follow_the_mrt_design()
    {
        using var host = db.CreateSearchHost();
        const string C = "QM";
        const int X = 910_001, Y = 910_002, Future = 910_003, Closed = 910_004;
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.UpsertLineAsync(C, new TransitLineContract(1, "RDL", "mrt", "#D42E12", new NameContract("Red Line", null), 1), 1, default)));
        await WriteAsync(host, w => w.UpsertLineAsync(C, new TransitLineContract(2, "BLL", "mrt", "#005EC4", new NameContract("Blue Line", null), 2), 1, default));

        // Listing a at the centre of its public point cell (K-42: the read model measures from cell centres, so a listing
        // placed on a centre is stored exactly there). X (interchange of both lines) exactly 800 m east, Y 300 m north,
        // a future station 100 m and a closed one 150 m away. Listing c is on X (stored at its cell centre, within about
        // 106 m of X); listing far is > 2 km away.
        var anchor = PublicPointGrid.Snap(1.30, 103.80, 150);
        var east800 = await ProjectAsync(anchor.Latitude, anchor.Longitude, 800, 90);
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(X, "Xchange", east800, lines: [("RDL", "RD1"), ("BLL", "BL1")]), 1, default));
        var north300 = await ProjectAsync(anchor.Latitude, anchor.Longitude, 300, 0);
        var south100 = await ProjectAsync(anchor.Latitude, anchor.Longitude, 100, 180);
        var west150 = await ProjectAsync(anchor.Latitude, anchor.Longitude, 150, 270);
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Y, "Yew", north300, lines: [("RDL", "RD2")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Future, "Future", south100, opened: new DateOnly(2030, 1, 1), lines: [("RDL", "RD3")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Closed, "Closed", west150, closed: new DateOnly(2020, 1, 1), lines: [("BLL", "BL9")]), 1, default));

        var a = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room a") with { Location = new PointContract(anchor.Latitude, anchor.Longitude) });
        var c = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room c") with { Location = new PointContract(east800.Lat, east800.Lng) });
        var far = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room far") with { Location = new PointContract(1.40, 103.90) });
        foreach (var d in new[] { a, c, far })
        {
            await SearchReadModelTests.IndexAsync(host, d);
        }

        // Distance exactly maxDistanceM is included; the nearest station shown is among the selected ones.
        var exact = await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [X], MaxDistanceM = 800 } });
        Assert.Equal(new[] { a.ListingId, c.ListingId }.Order(), exact.Page!.Items.Select(i => i.ListingId).Order());
        var aExact = exact.Page.Items.Single(i => i.ListingId == a.ListingId).NearestStation!;
        Assert.Equal((X, 800, "Xchange"), (aExact.StationId, aExact.DistanceM, aExact.NameEn));
        Assert.Equal(["RD1", "BL1"], aExact.Codes);
        Assert.Equal(["#D42E12", "#005EC4"], aExact.LineColours);
        Assert.DoesNotContain((await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [X], MaxDistanceM = 500 } })).Page!.Items, i => i.ListingId == a.ListingId);

        // An interchange selected through two lines matches each listing once; the nearer open station is shown (not the future one).
        var lines = await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Lines = ["RDL", "BLL"] } });
        Assert.Equal(new[] { a.ListingId, c.ListingId }.Order(), lines.Page!.Items.Select(i => i.ListingId).Order());
        Assert.Equal((Y, 300), (lines.Page.Items.Single(i => i.ListingId == a.ListingId).NearestStation!.StationId, lines.Page.Items.Single(i => i.ListingId == a.ListingId).NearestStation!.DistanceM));

        // Without a station filter every listing is returned, with the nearest open station within 2 km (or none).
        var all = await OkAsync(host, new SearchFilter { Country = C });
        Assert.Equal(Y, all.Page!.Items.Single(i => i.ListingId == a.ListingId).NearestStation!.StationId);
        Assert.Null(all.Page.Items.Single(i => i.ListingId == far.ListingId).NearestStation);

        // Future and closed stations cannot be selected; unknown lines are rejected.
        foreach (var bad in new[] { new LocationFilter { Stations = [Future] }, new LocationFilter { Stations = [Closed] }, new LocationFilter { Lines = ["ZZZ"] } })
        {
            var rejected = await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = bad });
            Assert.Equal(SearchOutcome.InvalidFilter, rejected.Outcome);
        }

        // nearest_mrt: closest first, paging without repeats; the count agrees.
        var page1 = await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [X, Y] }, Sort = SearchValues.NearestMrt }, pageSize: 1);
        var page2 = await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [X, Y] }, Sort = SearchValues.NearestMrt }, page1.Page!.NextCursor, pageSize: 1);
        Assert.Equal(c.ListingId, page1.Page.Items.Single().ListingId);
        Assert.Equal(a.ListingId, page2.Page!.Items.Single().ListingId);
        Assert.Null(page2.Page.NextCursor);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var count = await scope.ServiceProvider.GetRequiredService<SearchService>().CountAsync(new SearchFilter { Country = C, Location = new LocationFilter { Stations = [X, Y] } }, default);
            Assert.Equal(2, count.Count);
        }

        // A station that moves has its distances recomputed; an older version is ignored.
        var north1500 = await ProjectAsync(anchor.Latitude, anchor.Longitude, 1500, 0);
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Y, "Yew", north1500, lines: [("RDL", "RD2")]), 2, default)));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Y, "Yew", north300, lines: [("RDL", "RD2")]), 1, default)));
        var moved = await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Lines = ["RDL"], MaxDistanceM = 2000 } });
        Assert.Equal((X, 800), (moved.Page!.Items.Single(i => i.ListingId == a.ListingId).NearestStation!.StationId, moved.Page.Items.Single(i => i.ListingId == a.ListingId).NearestStation!.DistanceM));
        Assert.Equal(1500, await db.ScalarAsync<int>("admin", $"SELECT distance_m FROM search.listing_station_distance WHERE station_id = {Y} AND listing_id = '{a.ListingId}'"));
    }

    /// <summary>
    /// Phase 21: the page query joins the stations' listings once (K-48) and alert matching drops filters in memory first
    /// (K-121). Both must agree with the plain WHERE clause, which the count and the matching SQL use.
    /// </summary>
    [Fact]
    public async Task Random_station_filters_agree_between_page_count_and_alert_matching()
    {
        using var host = db.CreateSearchHost();
        const string C = "XA";
        const int Base = 915_000, Area = 9_150;
        var random = new Random(20261225);
        await WriteAsync(host, w => w.UpsertAreaAsync(C, new AreaContract(Area, "SYN-AREA-XA", "planning_area", null, new NameContract("Synthetic area", null)), 1, default));
        string[] lines = ["GNL", "PPL"];
        foreach (var (code, i) in lines.Select((l, i) => (l, i)))
        {
            await WriteAsync(host, w => w.UpsertLineAsync(C, new TransitLineContract(10 + i, code, "mrt", "#009645", new NameContract(code, null), i + 1), 1, default));
        }

        for (var i = 0; i < 6; i++)
        {
            (double, double) at = (1.30 + (random.NextDouble() * 0.03), 103.80 + (random.NextDouble() * 0.03));
            var opened = i == 5 ? new DateOnly(2090, 1, 1) : (DateOnly?)null;
            await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Base + i, $"Station {i}", at, opened, null, (lines[i % 2], $"{lines[i % 2][..2]}{i + 1}")), 1, default));
        }

        var listings = new List<Guid>();
        for (var i = 0; i < 40; i++)
        {
            var snapshot = SearchReadModelTests.Snapshot(C) with
            {
                Location = new PointContract(1.29 + (random.NextDouble() * 0.05), 103.79 + (random.NextDouble() * 0.05)),
                Price = new PriceContract(random.Next(4, 15) * 100m, "SGD", random.Next(2) == 0 ? "per_room" : "per_person", "monthly"),
            };
            await SearchReadModelTests.IndexAsync(host, ListingIndexProjection.Build(snapshot));
            listings.Add(snapshot.ListingId);
        }

        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<SearchService>();
        var readModel = scope.ServiceProvider.GetRequiredService<SqlSearchReadModel>();
        var options = scope.ServiceProvider.GetRequiredService<SearchOptions>();
        var context = scope.ServiceProvider.GetRequiredService<SearchDbContext>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (dropped, matched) = (0, 0);
        for (var n = 0; n < 60; n++)
        {
            var useLine = random.Next(3) == 0;
            var filter = new SearchFilter
            {
                Country = C,
                Location = new LocationFilter
                {
                    Stations = useLine ? null : [.. Enumerable.Range(0, 5).OrderBy(_ => random.Next()).Take(random.Next(1, 4)).Select(i => Base + i)],
                    Lines = useLine ? [lines[random.Next(2)]] : null,
                    MaxDistanceM = new int?[] { null, 250, 500, 1000, 2000 }[random.Next(5)],
                    Areas = random.Next(4) == 0 ? [Area] : null,
                },
                Price = random.Next(2) == 0 ? new PriceFilter { Basis = "per_room", Max = random.Next(4, 15) * 100 } : null,
            };

            var count = (await service.CountAsync(filter, default)).Count;
            foreach (var sort in new[] { SearchValues.NearestMrt, SearchValues.BestMatch })
            {
                var items = (await OkAsync(host, filter with { Sort = sort })).Page!.Items;
                Assert.Equal(count, items.Count);
                Assert.Equal(items.Count, items.Select(i => i.ListingId).Distinct().Count());
                if (sort == SearchValues.NearestMrt)
                {
                    // Area-only listings follow; the station they show is not a selected one and does not order them.
                    var byStation = (await service.CountAsync(filter with { Location = filter.Location! with { Areas = null } }, default)).Count;
                    var distances = items.Take((int)byStation).Select(i => i.NearestStation!.DistanceM).ToList();
                    Assert.Equal(distances.Order(), distances);
                }
            }

            foreach (var listing in listings.Take(10))
            {
                var hits = await readModel.MatchAsync([(filter, new ResolvedLocation(today))], [listing], now, default);
                var could = (await MatchPrefilter.LoadAsync(context, [listing], options, default)).CouldMatch(filter);
                Assert.True(could || hits.Count == 0, "The prefilter dropped a filter that matches.");
                dropped += could ? 0 : 1;
                matched += hits.Count;
            }
        }

        // The data must exercise both sides.
        Assert.True(dropped > 50 && matched > 20, $"dropped {dropped}, matched {matched}");
    }

    [Fact]
    public async Task Opening_dates_shown_distances_and_mixed_inputs_follow_the_rules()
    {
        using var host = db.CreateSearchHost();
        const string C = "QR";
        const int OpensToday = 950_001, ClosesToday = 950_002, Late = 950_003, Area = 950_101;
        var today = new DateOnly(2026, 12, 17); // DatabaseFixture.Now is 10:00 on 17 Dec in Singapore
        // The station arrives before its line: its colour is null, paired with its code.
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(OpensToday, "Opening", (1.30, 103.801), opened: today, lines: [("AAL", "AA1")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(ClosesToday, "Closing", (1.30, 103.8005), closed: today, lines: [("AAL", "AA2")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Late, "Late", (1.30, 103.80), opened: today.AddDays(1), lines: [("AAL", "AA3")]), 1, default));
        await WriteAsync(host, w => w.UpsertAreaAsync(C, new AreaContract(Area, "SYN-QR-AREA", "district", null, new NameContract("QR area", null)), 1, default));
        await WriteAsync(host, w => w.UpsertPostalPointAsync(C, new PostalPointContract("990001", new GeoContract(1.40, 103.90), Area), 1, default));

        var near = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Near") with { PostalCode = "990099" });
        var areaOnly = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Area only") with { Location = new PointContract(1.40, 103.90) });
        await SearchReadModelTests.IndexAsync(host, near);
        await SearchReadModelTests.IndexAsync(host, areaOnly);

        // Opening day is open; closing day is closed (opened_on <= today < closed_on).
        Assert.Equal(SearchOutcome.Ok, (await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [OpensToday] } })).Outcome);
        Assert.Equal(SearchOutcome.InvalidFilter, (await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [ClosesToday] } })).Outcome);

        // Stations OR an area with nearest_mrt: the area-only listing comes last without a station.
        var mixed = await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [OpensToday], Areas = [Area] }, Sort = SearchValues.NearestMrt });
        Assert.Equal([near.ListingId, areaOnly.ListingId], mixed.Page!.Items.Select(i => i.ListingId));
        var shown = mixed.Page.Items[0].NearestStation!;
        Assert.Equal(OpensToday, shown.StationId);
        var unfiltered = await OkAsync(host, new SearchFilter { Country = C });
        Assert.Equal(OpensToday, unfiltered.Page!.Items.Single(i => i.ListingId == near.ListingId).NearestStation!.StationId); // the late station 0 m away is not open yet
        // ≈ 111 m from the building point; measured from its public cell centre (K-42) and shown rounded to 50 m.
        Assert.Equal(150, shown.DistanceM);
        Assert.Equal(["AA1"], shown.Codes);
        Assert.Equal([null], shown.LineColours);
        Assert.Null(mixed.Page.Items[1].NearestStation); // no open station within 2 km

        // With an open station nearby that was not chosen, the area-only listing shows it, and still comes last.
        const int Other = 950_004;
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(Other, "Other", (1.40, 103.9005), lines: [("AAL", "AA4")]), 1, default));
        foreach (var sort in new[] { SearchValues.NearestMrt, SearchValues.BestMatch, SearchValues.Latest })
        {
            var both = await OkAsync(host, new SearchFilter { Country = C, Location = new LocationFilter { Stations = [OpensToday], Areas = [Area] }, Sort = sort });
            Assert.Equal(OpensToday, both.Page!.Items.Single(i => i.ListingId == near.ListingId).NearestStation!.StationId);
            Assert.Equal(Other, both.Page.Items.Single(i => i.ListingId == areaOnly.ListingId).NearestStation!.StationId);
            if (sort == SearchValues.NearestMrt)
            {
                Assert.Equal(areaOnly.ListingId, both.Page.Items[1].ListingId);
            }
        }

        // A viewport narrows a station search.
        var viewport = new ViewportFilter { South = 1.35, West = 103.85, North = 1.45, East = 103.95 };
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<SearchService>();
        Assert.Equal(0, (await service.CountAsync(new SearchFilter { Country = C, Location = new LocationFilter { Stations = [OpensToday], Viewport = viewport } }, default)).Count);
        Assert.Equal(1, (await service.CountAsync(new SearchFilter { Country = C, Location = new LocationFilter { Stations = [OpensToday], Areas = [Area], Viewport = viewport } }, default)).Count);
    }

    [Fact]
    public async Task Areas_postal_codes_and_points_combine_with_or_and_the_viewport_narrows()
    {
        using var host = db.CreateSearchHost();
        const string C = "QN";
        const int Region = 920_001, District = 920_002, Other = 920_003;
        var a = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room a"));
        await SearchReadModelTests.IndexAsync(host, a);

        await WriteAsync(host, w => w.UpsertAreaAsync(C, new AreaContract(Region, "SYN-REGION", "region", null, new NameContract("Region", null)), 1, default));
        await WriteAsync(host, w => w.UpsertAreaAsync(C, new AreaContract(District, "SYN-DISTRICT", "district", Region, new NameContract("District", null)), 1, default));
        await WriteAsync(host, w => w.UpsertAreaAsync(C, new AreaContract(Other, "SYN-OTHER", "district", null, new NameContract("Other", null)), 1, default));
        // The postal point arrives after listing a: a's area is set by the postal update.
        await WriteAsync(host, w => w.UpsertPostalPointAsync(C, new PostalPointContract("990001", new GeoContract(1.30, 103.80), District), 1, default));
        await WriteAsync(host, w => w.UpsertPostalPointAsync(C, new PostalPointContract("990009", new GeoContract(1.35, 103.85), Other), 1, default));

        var b = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room b") with { Location = new PointContract(1.35, 103.85), PostalCode = "990009" });
        var c = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room c") with { Location = new PointContract(1.30, 103.805), PostalCode = "990077" });
        await SearchReadModelTests.IndexAsync(host, b);
        await SearchReadModelTests.IndexAsync(host, c);

        async Task Expect(LocationFilter location, params ListingIndexDocument[] expected)
        {
            var result = await OkAsync(host, new SearchFilter { Country = C, Location = location });
            Assert.Equal(expected.Select(e => e.ListingId).Order(), result.Page!.Items.Select(i => i.ListingId).Order());
        }

        var pointB = new PointFilter { Lat = 1.35, Lng = 103.85, RadiusM = 200 };
        var aroundAc = new ViewportFilter { South = 1.29, West = 103.79, North = 1.31, East = 103.81 };
        await Expect(new LocationFilter { Areas = [Region] }, a);
        await Expect(new LocationFilter { Areas = [Other] }, b);
        await Expect(new LocationFilter { PostalCode = "990 001" }, a, c);
        await Expect(new LocationFilter { Point = pointB }, b);
        await Expect(new LocationFilter { Areas = [Region], Point = pointB }, a, b);
        await Expect(new LocationFilter { Areas = [Region], Point = pointB, Viewport = aroundAc }, a);
        await Expect(new LocationFilter { Viewport = aroundAc }, a, c);

        foreach (var (bad, field) in new[] { (new LocationFilter { PostalCode = "123456" }, "location.postalCode"), (new LocationFilter { Areas = [929_999] }, "location.areas") })
        {
            var rejected = await SearchReadModelTests.SearchAsync(host, new SearchFilter { Country = C, Location = bad });
            Assert.Equal(SearchOutcome.InvalidFilter, rejected.Outcome);
            Assert.Contains(field, rejected.Errors!.Keys);
        }
    }

    [Fact]
    public async Task A_point_sorts_the_nearest_first_and_shows_coarse_distances()
    {
        using var host = db.CreateSearchHost();
        const string C = "XP";
        var documents = new List<ListingIndexDocument>();
        foreach (var (title, latitude) in new[] { ("far", 1.318), ("next", 1.309), ("here", 1.30), ("outside", 1.35) })
        {
            var document = ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Room " + title) with { Location = new PointContract(latitude, 103.80) });
            await SearchReadModelTests.IndexAsync(host, document);
            documents.Add(document);
        }

        var filter = new SearchFilter
        {
            Country = C,
            Location = new LocationFilter { Point = new PointFilter { Lat = 1.30, Lng = 103.80, RadiusM = 3000, PostalCode = "990 001" } },
            Sort = SearchValues.NearestPoint,
        };
        var items = new List<SearchItem>();
        string? cursor = null;
        do
        {
            var page = await SearchReadModelTests.SearchAsync(host, filter, cursor, pageSize: 1);
            Assert.Equal(SearchOutcome.Ok, page.Outcome);
            items.AddRange(page.Page!.Items);
            cursor = page.Page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal([documents[2].ListingId, documents[1].ListingId, documents[0].ListingId], items.Select(i => i.ListingId));
        Assert.All(items, i => Assert.Equal(0, i.DistanceFromPointM!.Value % 100));
        Assert.Equal(100, items[0].DistanceFromPointM);
        Assert.InRange(items[1].DistanceFromPointM!.Value, 900, 1100);
        Assert.InRange(items[2].DistanceFromPointM!.Value, 1900, 2100);
        Assert.All((await OkAsync(host, new SearchFilter { Country = C })).Page!.Items, i => Assert.Null(i.DistanceFromPointM));
    }

    [Fact]
    public async Task Station_autocomplete_matches_codes_and_names_of_open_stations()
    {
        using var host = db.CreateSearchHost();
        const string C = "QO";
        await WriteAsync(host, w => w.UpsertLineAsync(C, new TransitLineContract(1, "GRL", "mrt", "#009645", new NameContract("Green Line", null), 1), 1, default));
        await WriteAsync(host, w => w.UpsertLineAsync(C, new TransitLineContract(2, "PRL", "mrt", "#9900AA", new NameContract("Purple Line", null), 2), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(930_001, "Olive Grove", (1.30, 103.80), lines: [("GRL", "GR4"), ("PRL", "PR7")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(930_002, "Orchid Park", (1.31, 103.80), lines: [("GRL", "GR5")]), 1, default));
        await WriteAsync(host, w => w.UpsertStationAsync(C, Station(930_003, "Olive Future", (1.32, 103.80), opened: new DateOnly(2031, 1, 1), lines: [("GRL", "GR6")]), 1, default));

        await using var scope = host.Services.CreateAsyncScope();
        var transit = scope.ServiceProvider.GetRequiredService<TransitService>();
        var byName = await transit.SuggestStationsAsync(C, "oli", null, default);
        var olive = Assert.Single(byName!);
        Assert.True(olive.IsInterchange);
        Assert.Equal(["GR4", "PR7"], olive.Lines.Select(l => l.StationCode));
        Assert.Equal("#9900AA", olive.Lines[1].Colour);
        Assert.Equal(930_002, Assert.Single((await transit.SuggestStationsAsync(C, "gr5", null, default))!).StationId);
        Assert.Equal(930_001, (await transit.SuggestStationsAsync(C, "Olive Grov", null, default))![0].StationId);
        Assert.Empty((await transit.SuggestStationsAsync(C, "%", null, default))!);
        Assert.Equal(["GRL", "PRL"], (await transit.ListLinesAsync(C, default))!.Select(l => l.Code));
    }
}
