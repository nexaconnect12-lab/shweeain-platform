extern alias SearchApi;

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SearchApi::ShweEain.Search.Api.Listings;
using ShweEain.Search.Application;
using static ShweEain.Core.IntegrationTests.SearchReadModelTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary><c>POST /search/v1/listings</c> and <c>/count</c> through the real Search.Api host, as its read-only role <c>shweeain_search_api</c> (K-35).</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchApiTests(DatabaseFixture db) : IDisposable
{
    private readonly ApiFactory _factory = new(db);

    public void Dispose() => _factory.Dispose();

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> PostAsync(string path, string json)
    {
        using var client = _factory.CreateClient();
        using var response = await client.PostAsync(new Uri(path, UriKind.Relative), Json(json));
        var raw = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(raw).RootElement.Clone(), raw);
    }

    [Fact]
    public async Task Results_use_string_money_and_hide_advertiser_and_address_data()
    {
        using var host = db.CreateSearchHost();
        var doc = ListingIndexProjection.Build(Snapshot("QE"));
        await IndexAsync(host, doc);

        var (status, body, raw) = await PostAsync("/search/v1/listings", """{ "country": "QE" }""");

        Assert.Equal(HttpStatusCode.OK, status);
        var item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal(doc.ListingId, item.GetProperty("listingId").GetGuid());
        Assert.Equal("1000.00", item.GetProperty("price").GetProperty("amount").GetString());
        Assert.Equal("2000.00", item.GetProperty("costEstimate").GetProperty("moveIn").GetProperty("amount").GetString());
        Assert.True(item.GetProperty("lease").GetProperty("termsStated").GetBoolean());
        Assert.Equal("best_match", body.GetProperty("sort").GetString());
        Assert.Empty(body.GetProperty("suggestions").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("nextCursor").ValueKind);
        Assert.DoesNotContain("advertiser" + "Id", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(doc.AdvertiserId.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("990001", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Station_search_returns_the_nearest_station_and_the_picker_endpoints_answer()
    {
        using var host = db.CreateSearchHost();
        const string C = "QP";
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var writer = scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>();
            await writer.UpsertLineAsync(C, new TransitLineContract(1, "TLL", "mrt", "#112233", new NameContract("Teal Line", "တီးလ်"), 1), 1, default);
            await writer.UpsertStationAsync(C, new TransitStationContract(940_001, "SYN-STN-TEAL", new NameContract("Teal Point", null), new GeoContract(1.301, 103.80), new DateOnly(2000, 1, 1), null,
                [new StationLineContract("TLL", "TL1", 1)]), 1, default);
            // Phase 19: a closed and a not-yet-open station, which the directory leaves out.
            await writer.UpsertStationAsync(C, new TransitStationContract(940_002, "SYN-STN-OLD", new NameContract("Old Teal", null), new GeoContract(1.302, 103.80), new DateOnly(2000, 1, 1), new DateOnly(2001, 1, 1),
                [new StationLineContract("TLL", "TL2", 1)]), 1, default);
            await writer.UpsertStationAsync(C, new TransitStationContract(940_003, "SYN-STN-NEW", new NameContract("New Teal", null), new GeoContract(1.303, 103.80), new DateOnly(2999, 1, 1), null,
                [new StationLineContract("TLL", "TL3", 1)]), 1, default);
            await writer.UpsertAreaAsync(C, new AreaContract(940_101, "SYN-TEAL", "region", null, new NameContract("Teal Region", "တီးလ်")), 1, default);
            await writer.UpsertAreaAsync(C, new AreaContract(940_102, "SYN-BAY", "planning_area", 940_101, new NameContract("Bay Town", null)), 1, default);
            await writer.UpsertAreaAsync(C, new AreaContract(940_103, "SYN-D99", "district", 940_102, new NameContract("District 99", null)), 1, default);
        }

        await IndexAsync(host, ListingIndexProjection.Build(Snapshot(C)));

        var (status, body, raw) = await PostAsync("/search/v1/listings", """{ "country": "QP", "location": { "stations": [940001], "maxDistanceM": 250 }, "sort": "nearest_mrt" }""");
        Assert.True(status == HttpStatusCode.OK, raw);
        var station = Assert.Single(body.GetProperty("items").EnumerateArray()).GetProperty("nearestStation");
        Assert.Equal(940_001, station.GetProperty("stationId").GetInt32());
        Assert.Equal("Teal Point", station.GetProperty("name").GetProperty("en").GetString());
        Assert.Equal("TL1", station.GetProperty("codes")[0].GetString());
        // ≈ 111 m from the building point; measured from its public cell centre (K-42) and shown rounded to 50 m.
        Assert.Equal(150, station.GetProperty("distanceM").GetInt32());
        Assert.True(station.GetProperty("straightLine").GetBoolean());
        Assert.Equal((1.301, 103.8), (station.GetProperty("location").GetProperty("lat").GetDouble(), station.GetProperty("location").GetProperty("lng").GetDouble()));
        Assert.Equal(JsonValueKind.Number, body.GetProperty("items")[0].GetProperty("approximateLocation").GetProperty("lat").ValueKind);

        var (unknown, problem, _) = await PostAsync("/search/v1/listings/count", """{ "country": "QP", "location": { "stations": [940999] } }""");
        Assert.Equal(HttpStatusCode.BadRequest, unknown);
        Assert.Contains("location.stations", problem.GetRawText(), StringComparison.Ordinal);

        using var client = _factory.CreateClient();
        using var suggestions = await client.GetAsync(new Uri("/search/v1/transit/stations?country=QP&q=teal", UriKind.Relative));
        var suggestion = JsonDocument.Parse(await suggestions.Content.ReadAsStringAsync()).RootElement.GetProperty("items")[0];
        Assert.Equal(940_001, suggestion.GetProperty("stationId").GetInt32());
        Assert.Equal("#112233", suggestion.GetProperty("lines")[0].GetProperty("colour").GetString());
        Assert.False(suggestion.GetProperty("interchange").GetBoolean());
        using var lines = await client.GetAsync(new Uri("/search/v1/transit/lines?country=QP", UriKind.Relative));
        Assert.Contains("\"TLL\"", await lines.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var missing = await client.GetAsync(new Uri("/search/v1/transit/stations?country=QP", UriKind.Relative));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        // Phase 19: the whole open-station directory for the website's MRT pages.
        using var directory = await client.GetAsync(new Uri("/search/v1/transit/directory?country=QP", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, directory.StatusCode);
        var stations = JsonDocument.Parse(await directory.Content.ReadAsStringAsync()).RootElement.GetProperty("items");
        Assert.Contains(stations.EnumerateArray(), s => s.GetProperty("stationId").GetInt32() == 940_001);
        Assert.DoesNotContain(stations.EnumerateArray(), s => s.GetProperty("stationId").GetInt32() is 940_002 or 940_003);
        var teal = stations.EnumerateArray().Single(s => s.GetProperty("stationId").GetInt32() == 940_001);
        Assert.Equal("TL1", teal.GetProperty("lines")[0].GetProperty("stationCode").GetString());
        Assert.Equal("#112233", teal.GetProperty("lines")[0].GetProperty("colour").GetString());
        // Regions and towns for the area picker; postal districts are left out.
        using var areaList = await client.GetAsync(new Uri("/search/v1/areas?country=QP", UriKind.Relative));
        var areas = JsonDocument.Parse(await areaList.Content.ReadAsStringAsync()).RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal([940_102, 940_101], areas.Select(a => a.GetProperty("areaId").GetInt32()));
        Assert.Equal(940_101, areas[0].GetProperty("parentId").GetInt32());
        Assert.Equal("planning_area", areas[0].GetProperty("type").GetString());
        Assert.Equal("တီးလ်", areas[1].GetProperty("name").GetProperty("my").GetString());
        using var badAreas = await client.GetAsync(new Uri("/search/v1/areas?country=sg", UriKind.Relative));
        Assert.Equal(HttpStatusCode.BadRequest, badAreas.StatusCode);

        using var badCountry = await client.GetAsync(new Uri("/search/v1/transit/directory?country=sg", UriKind.Relative));
        Assert.Equal(HttpStatusCode.BadRequest, badCountry.StatusCode);
    }

    [Fact]
    public async Task The_sitemap_lists_only_searchable_listings()
    {
        using var host = db.CreateSearchHost();
        var visible = ListingIndexProjection.Build(Snapshot("QS"));
        await IndexAsync(host, visible);
        var expired = Snapshot("QS") with { ExpiresAt = DatabaseFixture.Now.AddDays(-1) };
        await IndexAsync(host, ListingIndexProjection.Build(expired));

        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/search/v1/sitemap/listings?country=QS", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var ids = root.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("listingId").GetGuid()).ToList();
        Assert.Equal([visible.ListingId], ids);
        Assert.Equal(1, root.GetProperty("pageCount").GetInt32());
        using var past = await client.GetAsync(new Uri("/search/v1/sitemap/listings?country=QS&page=5", UriKind.Relative));
        Assert.Empty(JsonDocument.Parse(await past.Content.ReadAsStringAsync()).RootElement.GetProperty("items").EnumerateArray());
        using var negative = await client.GetAsync(new Uri("/search/v1/sitemap/listings?country=QS&page=-1", UriKind.Relative));
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
    }

    [Fact]
    public async Task Sitemap_pages_are_reused_for_a_while_and_have_their_own_limit()
    {
        using var host = db.CreateSearchHost();
        await IndexAsync(host, ListingIndexProjection.Build(Snapshot("QV")));
        using var factory = new ApiFactory(db, new Dictionary<string, string?> { ["Search:SitemapRequestsPerMinute"] = "3" });
        using var client = factory.CreateClient();
        async Task<int> CountAsync(string country)
        {
            using var response = await client.GetAsync(new Uri("/search/v1/sitemap/listings?country=" + country, UriKind.Relative));
            return response.IsSuccessStatusCode
                ? JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("items").GetArrayLength()
                : -(int)response.StatusCode;
        }

        Assert.Equal(1, await CountAsync("QV"));
        await IndexAsync(host, ListingIndexProjection.Build(Snapshot("QV")));
        Assert.Equal(1, await CountAsync("QV"));
        Assert.Equal(0, await CountAsync("QX"));
        Assert.Equal(-429, await CountAsync("QV"));
        using var search = await client.GetAsync(new Uri("/search/v1/areas?country=QV", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
    }

    [Fact]
    public async Task One_listing_is_found_as_a_card_only_while_search_shows_it()
    {
        using var host = db.CreateSearchHost();
        var visible = ListingIndexProjection.Build(Snapshot("QU"));
        await IndexAsync(host, visible);
        var expired = ListingIndexProjection.Build(Snapshot("QU") with { ExpiresAt = DatabaseFixture.Now.AddDays(-1) });
        await IndexAsync(host, expired);

        using var client = _factory.CreateClient();
        using var found = await client.GetAsync(new Uri($"/search/v1/listings/{visible.ListingId}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var card = JsonDocument.Parse(await found.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(visible.ListingId, card.GetProperty("listingId").GetGuid());
        Assert.True(card.TryGetProperty("nearestStation", out _));
        foreach (var id in new[] { expired.ListingId, Guid.NewGuid() })
        {
            using var missing = await client.GetAsync(new Uri($"/search/v1/listings/{id}", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
    }

    [Fact]
    public async Task Cursors_page_through_results_and_tampered_cursors_are_rejected()
    {
        using var host = db.CreateSearchHost();
        await IndexAsync(host, ListingIndexProjection.Build(Snapshot("QG")));
        await IndexAsync(host, ListingIndexProjection.Build(Snapshot("QG")));

        var (_, first, _) = await PostAsync("/search/v1/listings?pageSize=1", """{ "country": "QG", "sort": "latest" }""");
        var cursor = first.GetProperty("nextCursor").GetString()!;
        var (status, second, _) = await PostAsync($"/search/v1/listings?pageSize=1&cursor={Uri.EscapeDataString(cursor)}", """{ "country": "QG", "sort": "latest" }""");
        var (badStatus, bad, _) = await PostAsync($"/search/v1/listings?cursor={Uri.EscapeDataString("x" + cursor)}", """{ "country": "QG", "sort": "latest" }""");
        var (otherStatus, _, _) = await PostAsync($"/search/v1/listings?cursor={Uri.EscapeDataString(cursor)}", """{ "country": "QG" }""");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEqual(first.GetProperty("items")[0].GetProperty("listingId").GetGuid(), second.GetProperty("items")[0].GetProperty("listingId").GetGuid());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, badStatus);
        Assert.Equal("search.invalid_cursor", bad.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, otherStatus);
    }

    [Theory]
    [InlineData("""{ "roomType": ["master"] }""", "roomType")]
    [InlineData("""{ "price": { "min": 500 } }""", "price.basis")]
    [InlineData("""{ "location": { "stations": [101] } }""", "location")]
    [InlineData("""{ "groupSize": 20 }""", "groupSize")]
    public async Task Invalid_filters_get_problem_details_with_field_errors(string json, string field)
    {
        var (status, body, _) = await PostAsync("/search/v1/listings", json);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("search.invalid_filter", body.GetProperty("code").GetString());
        Assert.Contains(body.GetProperty("errors").EnumerateObject(), e => e.Name.Contains(field, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Count_and_media_type_and_size_limits()
    {
        using var host = db.CreateSearchHost();
        await IndexAsync(host, ListingIndexProjection.Build(Snapshot("QH")));
        using var client = _factory.CreateClient();

        var (status, body, _) = await PostAsync("/search/v1/listings/count", """{ "country": "QH" }""");
        using var text = await client.PostAsync(new Uri("/search/v1/listings", UriKind.Relative), new StringContent("{}", Encoding.UTF8, "text/plain"));
        using var huge = await client.PostAsync(new Uri("/search/v1/listings", UriKind.Relative), Json("{ \"keywords\": \"" + new string('a', 20_000) + "\" }"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1, body.GetProperty("count").GetInt64());
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, text.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, huge.StatusCode);
    }

    [Fact]
    public async Task Requests_over_the_per_client_limit_are_refused_with_429()
    {
        using var factory = new ApiFactory(db, new Dictionary<string, string?> { ["Search:CountRequestsPerMinute"] = "2" });
        using var client = factory.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            using var response = await client.PostAsync(new Uri("/search/v1/listings/count", UriKind.Relative), Json("""{ "country": "QM" }"""));
            statuses.Add(response.StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        using var search = await client.PostAsync(new Uri("/search/v1/listings", UriKind.Relative), Json("""{ "country": "QM" }"""));
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
    }

    [Fact]
    public async Task Concurrent_searches_never_share_a_connection()
    {
        // Regression (Phase 09 benchmark): the page reader was disposed twice; the second dispose drained a pooled
        // connection another request was already using, which corrupted the protocol and exhausted the pool.
        using var host = db.CreateSearchHost();
        const string C = "QK";
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var writer = scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>();
            await writer.UpsertLineAsync(C, new TransitLineContract(1, "KKL", "mrt", "#445566", new NameContract("Kay Line", null), 1), 1, default);
            await writer.UpsertStationAsync(C, new TransitStationContract(961_001, "SYN-STN-KAY", new NameContract("Kay Point", null), new GeoContract(1.301, 103.80), new DateOnly(2000, 1, 1), null,
                [new StationLineContract("KKL", "KK1", 1)]), 1, default);
        }

        for (var i = 0; i < 30; i++)
        {
            await IndexAsync(host, ListingIndexProjection.Build(Snapshot(C) with { ListingId = Guid.CreateVersion7() }));
        }

        using var factory = new ApiFactory(db, new Dictionary<string, string?> { ["Search:SearchRequestsPerMinute"] = "100000" });
        using var client = factory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(20);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90)); // a corrupted pool hangs rather than fails
        var statuses = new System.Collections.Concurrent.ConcurrentBag<HttpStatusCode>();
        await Parallel.ForEachAsync(Enumerable.Range(0, 600), new ParallelOptions { MaxDegreeOfParallelism = 48, CancellationToken = deadline.Token }, async (i, ct) =>
        {
            var json = i % 2 == 0
                ? """{ "country": "QK", "location": { "stations": [961001], "maxDistanceM": 2000 }, "sort": "best_match" }"""
                : """{ "country": "QK", "location": { "stations": [961001], "maxDistanceM": 2000 }, "sort": "nearest_mrt" }""";
            using var response = await client.PostAsync(new Uri("/search/v1/listings?pageSize=5", UriKind.Relative), Json(json), ct);
            statuses.Add(response.StatusCode);
        });

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
    }

    private sealed class ApiFactory(DatabaseFixture db, IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<SearchApiAssembly>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>(settings ?? new Dictionary<string, string?>())
            {
                ["Postgres:Host"] = db.Host,
                ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Postgres:Database"] = "shweeain",
                ["Postgres:Username"] = "shweeain_search_api", // Search.Api's read-only role (K-35)
                ["Postgres:Password"] = db.PasswordOf("shweeain_search_api"),
                ["Redis:Host"] = "127.0.0.1",
                ["Redis:Port"] = "1",
                ["Redis:Password"] = "unused",
                ["Auth:Authority"] = ShweEain.Testing.TestTokens.Issuer,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                ShweEain.Testing.TestTokens.UseTestKeys(services);
            });
        }
    }
}
