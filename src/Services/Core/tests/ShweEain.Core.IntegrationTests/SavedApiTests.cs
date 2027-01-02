extern alias SearchApi;

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SearchApi::ShweEain.Search.Api.Listings;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure;
using ShweEain.Testing;
using static ShweEain.Core.IntegrationTests.SearchReadModelTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Saved rooms and saved searches through the real Search.Api host, and the alert matcher (FR-TEN-01, FR-SRCH-17;
/// Phase 16, ADR-0016). Each test uses its own synthetic country code so matches from other tests cannot interfere.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SavedApiTests(DatabaseFixture db) : IDisposable
{
    private const string Listings = "/search/v1/saved-listings";
    private const string Searches = "/search/v1/saved-searches";
    private static readonly string Key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()); // synthetic
    private readonly ApiFactory _factory = new(db);

    public void Dispose() => _factory.Dispose();

    private static (Guid Subject, string Token) User()
    {
        var subject = Guid.CreateVersion7();
        return (subject, TestTokens.Create(subject, emailVerified: true));
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw, string? CacheControl)> SendAsync(HttpMethod method, string path, string? token, string? json = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var body = raw.Length > 0 && raw[0] is '{' or '[' ? JsonDocument.Parse(raw).RootElement.Clone() : default;
        return (response.StatusCode, body, raw, response.Headers.CacheControl?.ToString());
    }

    private static ShweEain.Core.Api.Export.SearchApiSavedItemsReader Reader(HttpClient http, string? key = null) =>
        new(http, Microsoft.Extensions.Options.Options.Create(new ShweEain.Core.Api.Export.ExportOptions { SavedItemsKey = key ?? Key }), new FixedClock(DatabaseFixture.Now));

    private static string Canonical(JsonElement json) => JsonSerializer.Serialize(json);

    [Fact]
    public async Task Saved_items_without_a_token_need_a_ticket_that_is_fresh_unchanged_and_for_that_person()
    {
        var key = SavedItemsTicket.Key(Key)!;
        var good = SavedItemsTicket.Create(key, Guid.CreateVersion7(), DatabaseFixture.Now);
        var answer = await SendAsync(HttpMethod.Post, SavedItemsTicket.Path, null, JsonSerializer.Serialize(good, JsonSerializerOptions.Web));
        Assert.Equal((HttpStatusCode.OK, "no-store"), (answer.Status, answer.CacheControl));

        foreach (var bad in new[]
        {
            good with { UserId = Guid.CreateVersion7() },
            good with { Until = good.Until + 60 },
            good with { Signature = Convert.ToBase64String(new byte[32]) },
            good with { Signature = "x" },
            good with { Signature = null! },
            SavedItemsTicket.Create(key, good.UserId, DatabaseFixture.Now.AddMinutes(-3)),
            SavedItemsTicket.Create(new byte[32], good.UserId, DatabaseFixture.Now),
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, SavedItemsTicket.Path, null, JsonSerializer.Serialize(bad, JsonSerializerOptions.Web))).Status);
        }

        // A signed-in person gets no further with their own token.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, SavedItemsTicket.Path, User().Token, JsonSerializer.Serialize(good with { Signature = "x" }, JsonSerializerOptions.Web))).Status);
    }

    /// <summary>Runs the matcher until its queues are empty (the shared database holds candidates of other tests).</summary>
    internal static async Task MatchAsync(IHost search)
    {
        await using var scope = search.Services.CreateAsyncScope();
        var matching = scope.ServiceProvider.GetRequiredService<AlertMatching>();
        AlertPassResult result;
        do
        {
            result = await matching.RunOnceAsync(CancellationToken.None);
        }
        while (result.Listings > 0 || result.Requests > 0);
    }

    [Fact]
    public async Task Saved_rooms_are_private_idempotent_paged_and_marked_unavailable_when_the_listing_goes()
    {
        using var search = db.CreateSearchHost();
        var first = ListingIndexProjection.Build(Snapshot("QV", "First room"));
        var second = ListingIndexProjection.Build(Snapshot("QV", "Second room"));
        await IndexAsync(search, first);
        await IndexAsync(search, second);
        var (subject, token) = User();

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Listings, null)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, $"{Listings}/{first.ListingId}", token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, $"{Listings}/{first.ListingId}", token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, $"{Listings}/{second.ListingId}", token)).Status);
        var missing = await SendAsync(HttpMethod.Put, $"{Listings}/{Guid.NewGuid()}", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
        Assert.Equal("search.listing_not_found", missing.Body.GetProperty("code").GetString());

        var ids = await SendAsync(HttpMethod.Get, $"{Listings}/ids", token);
        Assert.Equal("no-store", ids.CacheControl);
        Assert.Equal(2, ids.Body.GetProperty("ids").GetArrayLength());

        var page = await SendAsync(HttpMethod.Get, Listings, token);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        var items = page.Body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.True(i.GetProperty("available").GetBoolean()));
        Assert.DoesNotContain(first.AdvertiserId.ToString(), page.Raw, StringComparison.OrdinalIgnoreCase);

        // Core.Api's data export reads them through this API with the person's own token, over all pages (ADR-0020).
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "Near work", "filter": { "country": "QV" }, "frequency": "instant" }""")).Status);
        _factory.Services.GetRequiredService<AlertOptions>().SavedListingsPageSize = 1;
        using (var http = _factory.CreateClient())
        {
            var exported = (await Reader(http).ReadAsync(token, CancellationToken.None)).ToDictionary(p => p.Name, p => JsonDocument.Parse(p.Json).RootElement);
            Assert.Equal(new[] { first.ListingId, second.ListingId }.Order(), exported["savedRooms"].EnumerateArray().Select(r => r.GetProperty("listingId").GetGuid()).Order());
            Assert.Equal("Near work", Assert.Single(exported["savedSearches"].EnumerateArray()).GetProperty("name").GetString());
            await Assert.ThrowsAsync<HttpRequestException>(() => Reader(http).ReadAsync("wrong", CancellationToken.None));

            // For a link, where there is no token: the same lists, with a ticket signed by the key both services have (K-204).
            var byLink = (await Reader(http).ReadByLinkAsync(subject, CancellationToken.None))!.ToDictionary(p => p.Name, p => p.Json);
            Assert.Equal(Canonical(exported["savedRooms"]), Canonical(JsonDocument.Parse(byLink["savedRooms"]).RootElement));
            Assert.Equal(Canonical(exported["savedSearches"]), Canonical(JsonDocument.Parse(byLink["savedSearches"]).RootElement));
            Assert.All(await Reader(http).ReadByLinkAsync(Guid.CreateVersion7(), CancellationToken.None) ?? [], part => Assert.Equal("[]", part.Json));
            Assert.Null(await Reader(http, key: "").ReadByLinkAsync(subject, CancellationToken.None));
            await Assert.ThrowsAsync<HttpRequestException>(() => Reader(http, key: Convert.ToBase64String(new byte[32])).ReadByLinkAsync(subject, CancellationToken.None));
        }

        _factory.Services.GetRequiredService<AlertOptions>().SavedListingsPageSize = 50;

        // Someone else sees none of it.
        Assert.Equal(0, (await SendAsync(HttpMethod.Get, $"{Listings}/ids", User().Token)).Body.GetProperty("ids").GetArrayLength());

        // The listing leaves the index: still saved, shown as unavailable, without its card.
        await using (var scope = search.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IListingIndexWriter>().RemoveAsync(first.ListingId, 2, CancellationToken.None);
        }

        var after = (await SendAsync(HttpMethod.Get, Listings, token)).Body.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("listingId").GetGuid() == first.ListingId);
        Assert.False(after.GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("listing").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Listings}/{first.ListingId}", token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Listings}/{first.ListingId}", token)).Status);
        Assert.Equal([second.ListingId], (await SendAsync(HttpMethod.Get, $"{Listings}/ids", token)).Body.GetProperty("ids").EnumerateArray().Select(e => e.GetGuid()));
    }

    [Theory]
    [InlineData("XR", """{ "viewport": { "south": 1.28, "west": 103.78, "north": 1.32, "east": 103.82 } }""")]
    [InlineData("XT", """{ "point": { "lat": 1.30, "lng": 103.80, "radiusM": 1000 } }""")]
    public async Task A_saved_place_never_tells_of_an_ad_that_names_only_the_town(string country, string location)
    {
        using var search = db.CreateSearchHost();
        var created = await SendAsync(HttpMethod.Post, Searches, User().Token, $$"""{ "name": "Place", "filter": { "country": "{{country}}", "location": {{location}} }, "frequency": "instant" }""");
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var id = created.Body.GetProperty("id").GetGuid();

        // All at the same place. An alert about the house would say that it is there (K-228, K-229).
        var flat = ListingIndexProjection.Build(Snapshot(country));
        await IndexAsync(search, flat);
        foreach (var type in new[] { "landed", "shophouse", "other" })
        {
            await IndexAsync(search, ListingIndexProjection.Build(Snapshot(country) with { PropertyType = type }));
        }

        await MatchAsync(search);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}' AND listing_id = '{flat.ListingId}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}'"));
    }

    [Fact]
    public async Task Saved_searches_are_validated_limited_and_alert_once_per_new_fitting_listing()
    {
        using var search = db.CreateSearchHost();
        var (subject, token) = User();

        var bad = await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "", "filter": { "country": "QW" }, "frequency": "instant" }""");
        Assert.Equal(HttpStatusCode.BadRequest, bad.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "x", "filter": { "country": "QW" }, "frequency": "hourly" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "x", "filter": { "country": "QW" }, "frequency": "instant", "extra": 1 }""")).Status);

        var created = await SendAsync(HttpMethod.Post, Searches, token, """
            { "name": "Cheap rooms", "filter": { "country": "QW", "price": { "basis": "per_room", "max": "1200" }, "sort": "price_asc" }, "frequency": "instant" }
            """);
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var id = created.Body.GetProperty("id").GetGuid();
        Assert.True(created.Body.GetProperty("alertsEnabled").GetBoolean());
        // The sort is not part of a saved search.
        Assert.False(created.Body.GetProperty("filter").TryGetProperty("sort", out var sort) && sort.ValueKind != JsonValueKind.Null);

        var other = await SendAsync(HttpMethod.Patch, $"{Searches}/{id}", User().Token, """{ "name": "Mine now" }""");
        Assert.Equal(HttpStatusCode.NotFound, other.Status);

        // A fitting new listing, one too expensive, and one of a listing the user already got an alert for.
        var fits = ListingIndexProjection.Build(Snapshot("QW"));
        var expensive = ListingIndexProjection.Build(Snapshot("QW") with { Price = new PriceContract(1500m, "SGD", "per_room", "monthly") });
        await IndexAsync(search, fits);
        await IndexAsync(search, expensive);
        await MatchAsync(search);
        await MatchAsync(search);

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}' AND listing_id = '{fits.ListingId}'"));
        var payload = JsonDocument.Parse(await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM alert.outbox WHERE payload->'data'->>'savedSearchId' = '{id}'")).RootElement;
        Assert.Equal("alert.matched", payload.GetProperty("eventType").GetString());
        var data = payload.GetProperty("data");
        Assert.Equal(subject, data.GetProperty("userId").GetGuid());
        Assert.Equal(fits.ListingId, data.GetProperty("listingId").GetGuid());
        Assert.Equal("Cheap rooms", data.GetProperty("savedSearchName").GetString());
        Assert.Equal("instant", data.GetProperty("frequency").GetString());

        // Alerts off: a new fitting listing is not delivered.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Patch, $"{Searches}/{id}", token, """{ "alertsEnabled": false }""")).Status);
        await IndexAsync(search, ListingIndexProjection.Build(Snapshot("QW")));
        await MatchAsync(search);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}'"));

        // The limit (10 by default).
        for (var i = 1; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, Searches, token, $$"""{ "name": "Search {{i}}", "filter": { "country": "QW" }, "frequency": "daily" }""")).Status);
        }

        var full = await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "One more", "filter": { "country": "QW" }, "frequency": "daily" }""");
        Assert.Equal(HttpStatusCode.Conflict, full.Status);
        Assert.Equal("search.saved_searches_limit", full.Body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Searches}/{id}", token)).Status);
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.alert_delivery WHERE saved_search_id = '{id}'"));
        Assert.Equal(9, (await SendAsync(HttpMethod.Get, Searches, token)).Body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task No_alert_for_your_own_listing_or_across_a_block_either_way()
    {
        using var search = db.CreateSearchHost();
        var (subject, token) = User();
        var created = await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "All", "filter": { "country": "QX" }, "frequency": "instant" }""");
        var id = created.Body.GetProperty("id").GetGuid();

        var own = ListingIndexProjection.Build(Snapshot("QX") with { AdvertiserId = subject });
        var blockedAdvertiser = Guid.CreateVersion7();
        var blocked = ListingIndexProjection.Build(Snapshot("QX") with { AdvertiserId = blockedAdvertiser });
        // An advertiser who blocked the searcher is not announced to them by an alert either.
        var blocking = Guid.CreateVersion7();
        var blockedBy = ListingIndexProjection.Build(Snapshot("QX") with { AdvertiserId = blocking });
        await using (var scope = search.Services.CreateAsyncScope())
        {
            var blocks = scope.ServiceProvider.GetRequiredService<IUserBlockWriter>();
            await blocks.ReplaceBlocksAsync(subject, 1, [blockedAdvertiser], CancellationToken.None);
            await blocks.ReplaceBlocksAsync(blocking, 1, [subject], CancellationToken.None);
        }

        var fine = ListingIndexProjection.Build(Snapshot("QX"));
        await IndexAsync(search, own);
        await IndexAsync(search, blocked);
        await IndexAsync(search, blockedBy);
        await IndexAsync(search, fine);
        await MatchAsync(search);

        var delivered = await db.ScalarAsync<string>("admin", $"SELECT string_agg(listing_id::text, ',') FROM alert.alert_delivery WHERE saved_search_id = '{id}'");
        Assert.Equal(fine.ListingId.ToString(), delivered);
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_saved_rooms_searches_and_pending_alerts()
    {
        using var search = db.CreateSearchHost();
        var (subject, token) = User();
        var listing = ListingIndexProjection.Build(Snapshot("QY"));
        await IndexAsync(search, listing);
        await MatchAsync(search); // before the search exists: no alert for it
        await SendAsync(HttpMethod.Put, $"{Listings}/{listing.ListingId}", token);
        await SendAsync(HttpMethod.Post, Searches, token, """{ "name": "All", "filter": { "country": "QY" }, "frequency": "instant" }""");
        await IndexAsync(search, ListingIndexProjection.Build(Snapshot("QY")));
        await MatchAsync(search);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.outbox WHERE payload->'data'->>'userId' = '{subject}' AND published_at IS NULL"));

        await using (var scope = search.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUserBlockWriter>().DeleteUserAsync(subject, 1, CancellationToken.None);
        }

        foreach (var table in new[] { "saved_listing", "saved_search", "alert_delivery" })
        {
            Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.{table} WHERE user_id = '{subject}'"));
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.outbox WHERE payload->'data'->>'userId' = '{subject}' AND published_at IS NULL"));
        var closed = await SendAsync(HttpMethod.Put, $"{Listings}/{listing.ListingId}", token);
        Assert.Equal(HttpStatusCode.Forbidden, closed.Status);
        Assert.Equal("search.account_closed", closed.Body.GetProperty("code").GetString());
    }

    private sealed class ApiFactory(DatabaseFixture db) : WebApplicationFactory<SearchApiAssembly>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Postgres:Host"] = db.Host,
                ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Postgres:Database"] = "shweeain",
                ["Postgres:Username"] = "shweeain_search_api", // Search.Api's read-only role (K-35)
                ["Postgres:Password"] = db.PasswordOf("shweeain_search_api"),
                ["Redis:Host"] = "127.0.0.1",
                ["Redis:Port"] = "1",
                ["Redis:Password"] = "unused",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Search:CursorSigningKey"] = Key,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
