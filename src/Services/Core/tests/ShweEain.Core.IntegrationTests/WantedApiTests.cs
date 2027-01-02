using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Testing;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Room Wanted and roommate ads through the real Core.Api host (FR-WNT-01, FR-WNT-02, FR-RMT-01; Phase 15): signed-in
/// only, no owner identity in responses, flagged text held for a moderator, lifecycle and repost rules, matching a live
/// listing with the search semantics, existing-tenant ads tied to the owner's live listing, and account closure.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class WantedApiTests(DatabaseFixture db) : IDisposable
{
    private const string Mine = "/wanted/v1/my-requests";
    private const string Others = "/wanted/v1/requests";
    private static readonly string[] InAppChat = ["in_app_chat"];
    private static readonly int[] FirstRoom = [0];
    private static readonly string[] QuietHome = ["quiet_home"];
    private static readonly string[] Tidy = ["tidy"];
    private static readonly string[] NonSmoking = ["non_smoking"];
    private static int _price = 2_100;

    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock);

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task Lifestyle_options_come_from_reference_data_and_are_public()
    {
        var options = await SendAsync(HttpMethod.Get, "/wanted/v1/lifestyle-options", null);
        Assert.Equal(HttpStatusCode.OK, options.Status);
        var keys = options.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("key").GetString()).ToList();
        Assert.Equal(10, keys.Count);
        Assert.Contains("non_smoking", keys);
        Assert.All(options.Body.GetProperty("items").EnumerateArray(), i => Assert.True(i.GetProperty("active").GetBoolean()));
        Assert.StartsWith("public", options.CacheControl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_signed_in_users_see_ads_and_never_who_posted_them()
    {
        var owner = User();
        var posted = await PostAsync(owner, Request());
        Assert.Equal(HttpStatusCode.Created, posted.Status);
        var ad = posted.Body.GetProperty("ad");
        var id = ad.GetProperty("id").GetGuid();
        Assert.Equal("active", posted.Body.GetProperty("state").GetString());
        Assert.True(ad.GetProperty("mine").GetBoolean());
        Assert.Equal("SGD", ad.GetProperty("criteria").GetProperty("budget").GetProperty("currency").GetString());
        Assert.Equal(["edit", "pause", "mark_found", "archive"], Strings(posted.Body.GetProperty("commands")));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Others, null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", null)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, Others, TestTokens.Create(Guid.CreateVersion7(), roles: []))).Status);

        var viewer = User();
        var detail = await SendAsync(HttpMethod.Get, $"{Others}/{id}", viewer.Token);
        Assert.Equal(HttpStatusCode.OK, detail.Status);
        Assert.Equal("no-store", detail.CacheControl);
        Assert.False(detail.Body.GetProperty("mine").GetBoolean());
        Assert.DoesNotContain(owner.Subject.ToString(), detail.Raw, StringComparison.OrdinalIgnoreCase);
        Assert.False(detail.Body.TryGetProperty("ownerId", out _));

        var page = await BrowseAllAsync(viewer, "kind=room_wanted");
        Assert.Contains(id, page);
    }

    [Fact]
    public async Task Text_with_contact_details_waits_for_a_moderator_who_cannot_decide_on_their_own_ad()
    {
        var owner = User();
        var posted = await PostAsync(owner, Request(description: "Please WhatsApp me at 9123 4567."));
        Assert.Equal(HttpStatusCode.Created, posted.Status);
        Assert.Equal("pending_review", posted.Body.GetProperty("state").GetString());
        Assert.Equal(["contact_details_in_text"], Strings(posted.Body.GetProperty("reviewReasons")));
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/admin/v1/wanted/review", User().Token)).Status);
        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/wanted/review", moderator);
        Assert.Contains(queue.Body.GetProperty("items").EnumerateArray(), i => i.GetProperty("ad").GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(owner.Subject.ToString(), queue.Raw, StringComparison.OrdinalIgnoreCase);

        var self = TestTokens.Admin(owner.Subject, ["user", "moderator"]);
        var own = await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{id}/approve", self);
        Assert.Equal(HttpStatusCode.Forbidden, own.Status);
        Assert.Equal("wanted.own_ad", own.Body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{id}/approve", moderator)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{id}/reject", moderator, """{ "reason": "misleading" }""")).Status);
    }

    [Fact]
    public async Task Preferred_amenities_are_shown_and_must_be_offered_unless_the_ad_already_has_them()
    {
        var owner = User();
        var catalog = (await SendAsync(HttpMethod.Get, "/listings/v1/amenities", null)).Body.GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("amenities").EnumerateArray()).Where(a => a.GetProperty("active").GetBoolean()).Select(a => a.GetProperty("id").GetInt32()).Order().ToList();
        var (first, second) = (catalog[0], catalog[1]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/listings/v1/amenities", TestTokens.Admin(Guid.CreateVersion7()))).Status); // the portal reads the names here
        static int[] Amenities(JsonElement ad) => [.. ad.GetProperty("criteria").GetProperty("preferredAmenityIds").EnumerateArray().Select(a => a.GetInt32())];

        var posted = await PostAsync(owner, Request(amenities: [second, first, second]));
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        Assert.Equal([first, second], Amenities(posted.Body.GetProperty("ad")));
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal([first, second], Amenities((await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Body));
        Assert.Empty(Amenities((await PostAsync(owner, Request())).Body.GetProperty("ad")));

        Assert.Equal("wanted.amenities_invalid", (await PostAsync(owner, Request(amenities: [999_999]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.amenities_invalid", (await PostAsync(owner, Request(amenities: [.. catalog.Take(11)]))).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(owner, Request(amenities: [.. Enumerable.Range(1, 21)]))).Status);
        Assert.True(catalog.Count >= 11);

        // 999999 stands for one staff no longer offer: it stays on the ad until its owner removes it, a new one is refused.
        await db.ExecuteAsync("admin", $"UPDATE wanted.wanted_ad SET preferred_amenity_ids = '{{{first},999999}}' WHERE id = '{id}'");
        async Task<(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl)> EditAsync(int[]? amenities)
        {
            var version = (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Body.GetProperty("version").GetInt64();
            return await SendAsync(HttpMethod.Put, $"{Mine}/{id}", owner.Token, Request(amenities: amenities, version: version));
        }

        Assert.Equal("wanted.amenities_invalid", (await EditAsync([first, 999_998])).Body.GetProperty("code").GetString());
        foreach (var (sent, kept) in new (int[]?, int[])[] { ([second, 999_999], [second, 999_999]), (null, [second, 999_999]), ([], []) })
        {
            // An app from before amenities sends none at all (null): the ad keeps what it has.
            var edited = await EditAsync(sent);
            Assert.True(edited.Status == HttpStatusCode.OK, edited.Raw);
            Assert.Equal(kept, Amenities((await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Body.GetProperty("ad")));
        }
    }

    [Fact]
    public async Task Areas_are_regions_or_towns_named_in_the_answer_and_kept_by_older_apps()
    {
        var owner = User();
        var (town, region, district) = (await AreaIdAsync("SYN-HARBOURSIDE"), await AreaIdAsync("SYN-WEST"), await AreaIdAsync("SYN-D01"));
        static string[] Names(JsonElement ad) => [.. ad.GetProperty("criteria").GetProperty("areas").EnumerateArray().Select(a => a.GetProperty("name").GetProperty("en").GetString()!).Order()];

        var posted = await PostAsync(owner, Request(areas: [town, region, town]));
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        Assert.Equal(["Synthetic Harbourside", "Synthetic West Region"], Names(posted.Body.GetProperty("ad")));
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal(2, Names((await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Body).Length);

        Assert.Equal("wanted.area_invalid", (await PostAsync(owner, Request(areas: [district]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.area_invalid", (await PostAsync(owner, Request(areas: [999_999]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.too_many_areas", (await PostAsync(owner, Request(areas: [1, 2, 3, 4, 5, 6]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.distance_invalid", (await PostAsync(owner, Request(areas: [town], distance: 500))).Body.GetProperty("code").GetString());

        // An app from before areas sends none at all: the ad keeps them. An empty list removes them.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"{Mine}/{id}", owner.Token, Request(budget: 950, version: 1))).Status);
        var mine = (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Body;
        Assert.Equal(2, Names(mine.GetProperty("ad")).Length);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"{Mine}/{id}", owner.Token, Request(areas: [], version: mine.GetProperty("version").GetInt64()))).Status);
        Assert.Empty(Names((await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Body.GetProperty("ad")));
    }

    [Fact]
    public async Task Posting_checks_values_against_reference_data_configuration_and_the_open_ads_limit()
    {
        var owner = User();
        var unverified = new Caller(owner.Subject, TestTokens.Create(owner.Subject, emailVerified: false));
        Assert.Equal("wanted.email_unverified", (await PostAsync(unverified, Request())).Body.GetProperty("code").GetString());

        var bad = await PostAsync(owner, Request(lifestyle: ["religion_x"]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.Status);
        Assert.Equal("wanted.lifestyle_invalid", bad.Body.GetProperty("code").GetString());
        Assert.Equal("wanted.station_invalid", (await PostAsync(owner, Request(stations: [999_999]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.distance_invalid", (await PostAsync(owner, Request(distance: 700, stations: [await StationIdAsync()]))).Body.GetProperty("code").GetString());
        Assert.Equal("wanted.line_invalid", (await PostAsync(owner, Request(lines: ["ZZ"]))).Body.GetProperty("code").GetString());
        var withLine = await PostAsync(owner, Request(lines: ["rdl"]));
        Assert.True(withLine.Status == HttpStatusCode.Created, withLine.Raw);
        Assert.Equal(["RDL"], Strings(withLine.Body.GetProperty("ad").GetProperty("criteria").GetProperty("lineCodes")));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"{Mine}/{withLine.Body.GetProperty("ad").GetProperty("id").GetGuid()}/archive", owner.Token)).Status);
        Assert.Equal("wanted.move_in_out_of_range", (await PostAsync(owner, Request(moveIn: "2026-12-01"))).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(owner, Request(kind: "landlord"))).Status);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await PostAsync(owner, Request())).Status);
        }

        var limit = await PostAsync(owner, Request());
        Assert.Equal(HttpStatusCode.Conflict, limit.Status);
        Assert.Equal("wanted.open_ads_limit", limit.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Lifecycle_edit_with_version_pause_found_repost_after_cooldown_and_delete()
    {
        var owner = User();
        var posted = (await PostAsync(owner, Request())).Body;
        var id = posted.GetProperty("ad").GetProperty("id").GetGuid();
        var version = posted.GetProperty("version").GetInt64();

        var edit = JsonNode.Parse(Request(budget: 1_200))!;
        edit["version"] = version;
        var edited = await SendAsync(HttpMethod.Put, $"{Mine}/{id}", owner.Token, edit.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        Assert.False(edited.Body.GetProperty("heldForReview").GetBoolean());
        Assert.Equal(1_200m, edited.Body.GetProperty("ad").GetProperty("ad").GetProperty("criteria").GetProperty("budget").GetProperty("max").GetDecimal());
        var stale = await SendAsync(HttpMethod.Put, $"{Mine}/{id}", owner.Token, edit.ToJsonString());
        Assert.Equal("wanted.concurrent_change", stale.Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, $"{Mine}/{id}", User().Token, edit.ToJsonString())).Status);

        Assert.Equal("paused", (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/pause", owner.Token)).Body.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);
        Assert.Equal("found", (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/mark-found", owner.Token)).Body.GetProperty("state").GetString());

        var early = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", owner.Token, """{ "moveIn": "2027-03-01" }""");
        Assert.Equal("wanted.repost_cooldown", early.Body.GetProperty("code").GetString());
        _clock.Now = DatabaseFixture.Now.AddHours(25);
        Assert.Equal("wanted.move_in_required", (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", owner.Token, "{}")).Body.GetProperty("code").GetString());
        var reposted = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", owner.Token, """{ "moveIn": "2027-03-01" }""");
        Assert.Equal(HttpStatusCode.OK, reposted.Status);
        Assert.Equal("active", reposted.Body.GetProperty("state").GetString());
        Assert.Equal("2027-03-01", reposted.Body.GetProperty("ad").GetProperty("criteria").GetProperty("moveIn").GetString());
        Assert.Equal(1, reposted.Body.GetProperty("repostCount").GetInt32());

        Assert.Equal("wanted.invalid_state", (await SendAsync(HttpMethod.Delete, $"{Mine}/{id}", owner.Token)).Body.GetProperty("code").GetString());
        await SendAsync(HttpMethod.Post, $"{Mine}/{id}/archive", owner.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Mine}/{id}", owner.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Status);

        // Maintenance expires ads past their validity, here a week after the move-in date.
        var other = (await PostAsync(owner, Request())).Body.GetProperty("ad").GetProperty("id").GetGuid();
        _clock.Now = DatabaseFixture.Now.AddDays(60);
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<WantedService>().ExpireDueAsync(CancellationToken.None) >= 1);
        }

        Assert.Equal("expired", (await SendAsync(HttpMethod.Get, $"{Mine}/{other}", owner.Token)).Body.GetProperty("state").GetString());
    }

    [Fact]
    public async Task An_advertiser_sees_the_requests_their_live_listing_fits()
    {
        var (advertiser, listingId, price) = await PublishedListingAsync();
        var station = await StationIdAsync();
        var seeker = User();
        var fits = await IdOf(PostAsync(seeker, Request(budget: price + 50, basis: "per_room", stations: [station], distance: 1500, rooms: ["common"])));
        // The nearest station of the test address is about 1.1 km away.
        var tooFar = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_room", stations: [station], distance: 1000)));
        var tooCheap = await IdOf(PostAsync(User(), Request(budget: price - 1, basis: "per_room")));
        var otherBasis = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_person")));
        var wrongRoom = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_room", rooms: ["master"])));
        // The address is in the town Harbourside of the central region; the area counts even when the stations are too far (Q-6).
        var (town, region, otherTown) = (await AreaIdAsync("SYN-HARBOURSIDE"), await AreaIdAsync("SYN-CENTRAL"), await AreaIdAsync("SYN-WESTGATE"));
        var inTown = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_room", areas: [town])));
        var inRegion = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_room", stations: [station], distance: 1000, areas: [region])));
        var elsewhere = await IdOf(PostAsync(User(), Request(budget: price + 50, basis: "per_room", areas: [otherTown])));
        var bigGroup = await IdOf(PostAsync(User(), Request(kind: "group_seeking", budget: price + 50, basis: "per_room", groupSize: 2)));

        // The real event payloads reach Search (ADR-0016): the listing index and the request replica.
        using var search = db.CreateSearchHost(clock: _clock);
        await IndexLocationsAsync(search);
        await IndexAsync(search, "listing.outbox", [listingId]);
        await IndexAsync(search, "wanted.outbox", [fits, tooFar, tooCheap, otherBasis, wrongRoom, inTown, inRegion, elsewhere, bigGroup]);

        Assert.True(await db.ScalarAsync<bool>("admin", $"SELECT EXISTS (SELECT 1 FROM search.room_listing_index WHERE listing_id = '{listingId}')"), "listing indexed");
        IReadOnlyList<Guid>? ids;
        await using (var scope = search.Services.CreateAsyncScope())
        {
            var query = scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.IWantedMatchQuery>();
            ids = await query.MatchListingAsync(advertiser.Subject, listingId, CancellationToken.None);
            Assert.NotNull(ids);
            Assert.Contains(fits, ids);
            Assert.Contains(inTown, ids);
            Assert.Contains(inRegion, ids);
            Assert.DoesNotContain(elsewhere, ids);
            Assert.DoesNotContain(tooFar, ids);
            Assert.DoesNotContain(tooCheap, ids);
            Assert.DoesNotContain(otherBasis, ids);
            Assert.DoesNotContain(wrongRoom, ids);
            Assert.DoesNotContain(bigGroup, ids);

            // Someone else's listing: nothing.
            Assert.Null(await query.MatchListingAsync(seeker.Subject, listingId, CancellationToken.None));
        }

        // Core returns the requests themselves, in the order asked, without their owners.
        var batch = await SendAsync(HttpMethod.Get, $"{Others}/batch?ids={fits},{tooCheap}", advertiser.Token);
        Assert.Equal(HttpStatusCode.OK, batch.Status);
        Assert.Equal([fits, tooCheap], batch.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        Assert.DoesNotContain("ownerId", batch.Raw, StringComparison.OrdinalIgnoreCase);
        var tooMany = string.Join(',', Enumerable.Range(0, 51).Select(_ => Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(HttpMethod.Get, $"{Others}/batch?ids={tooMany}", advertiser.Token)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{Others}/batch?ids=nope", advertiser.Token)).Status);

        // The matcher alerts the advertiser once about the request that fits (and only that one).
        await SavedApiTests.MatchAsync(search);
        await SavedApiTests.MatchAsync(search);

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.wanted_alert WHERE request_id = '{fits}' AND listing_id = '{listingId}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.wanted_alert WHERE request_id = '{tooCheap}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin",
            $"SELECT count(*) FROM alert.outbox WHERE payload->'data'->>'requestId' = '{fits}' AND payload->'data'->>'userId' = '{advertiser.Subject}'"));

        // Editing the request while it stays active queues it again, so advertisers who fit now are told; each advertiser
        // still hears about a request once.
        var edit = JsonNode.Parse(Request(budget: price + 100, basis: "per_room", stations: [station], distance: 1500, rooms: ["common"]))!;
        edit["version"] = (await SendAsync(HttpMethod.Get, $"{Mine}/{fits}", seeker.Token)).Body.GetProperty("version").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, $"{Mine}/{fits}", seeker.Token, edit.ToJsonString())).Status);
        await IndexAsync(search, "wanted.outbox", [fits]);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.wanted_candidate WHERE request_id = '{fits}'"));
        await SavedApiTests.MatchAsync(search);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM alert.wanted_alert WHERE request_id = '{fits}'"));

        // Withdrawing the request takes it out of the replica.
        await SendAsync(HttpMethod.Post, $"{Mine}/{fits}/pause", seeker.Token);
        await IndexAsync(search, "wanted.outbox", [fits]);
        await using (var scope = search.Services.CreateAsyncScope())
        {
            Assert.DoesNotContain(fits, (await scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.IWantedMatchQuery>()
                .MatchListingAsync(advertiser.Subject, listingId, CancellationToken.None))!);
        }
    }

    /// <summary>The station replica Search needs for distances, from the events of the fixture's location import.</summary>
    private async Task IndexLocationsAsync(Microsoft.Extensions.Hosting.IHost search)
    {
        var json = await db.ScalarAsync<string>("admin", "SELECT COALESCE(json_agg(payload ORDER BY aggregate_version, occurred_at, id), '[]')::text FROM location.outbox");
        await using var scope = search.Services.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.LocationEventProcessor>();
        foreach (var payload in JsonDocument.Parse(json).RootElement.EnumerateArray())
        {
            await processor.HandleAsync(Encoding.UTF8.GetBytes(payload.GetRawText()), CancellationToken.None);
        }
    }

    /// <summary>Feeds the outbox rows of the given aggregates to the Search indexer's processors, in order.</summary>
    private async Task IndexAsync(Microsoft.Extensions.Hosting.IHost search, string table, Guid[] aggregates)
    {
        var list = string.Join(',', aggregates.Select(a => $"'{a}'"));
        var json = await db.ScalarAsync<string>("admin",
            $"SELECT COALESCE(json_agg(payload ORDER BY aggregate_version, occurred_at), '[]')::text FROM {table} WHERE aggregate_id IN ({list})");
        await using var scope = search.Services.CreateAsyncScope();
        foreach (var payload in JsonDocument.Parse(json).RootElement.EnumerateArray())
        {
            var body = Encoding.UTF8.GetBytes(payload.GetRawText());
            _ = table == "listing.outbox"
                ? await scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.ListingEventProcessor>().HandleAsync(body, CancellationToken.None)
                : await scope.ServiceProvider.GetRequiredService<ShweEain.Search.Application.WantedEventProcessor>().HandleAsync(body, CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_existing_tenants_ad_needs_their_own_live_listing_and_shows_only_while_it_is_live()
    {
        var (advertiser, listingId, _) = await PublishedListingAsync();
        var foreign = await PostAsync(User(), TenantRequest(listingId));
        Assert.Equal("wanted.listing_invalid", foreign.Body.GetProperty("code").GetString());
        Assert.Equal("wanted.criteria_not_allowed", (await PostAsync(advertiser, Request(kind: "existing_tenant_seeking"))).Body.GetProperty("code").GetString());

        var posted = await PostAsync(advertiser, TenantRequest(listingId));
        Assert.Equal(HttpStatusCode.Created, posted.Status);
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        Assert.Equal(listingId, posted.Body.GetProperty("ad").GetProperty("linkedListingId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/listings/v1/my-listings/{listingId}/pause", advertiser.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);
        Assert.DoesNotContain(id, await BrowseAllAsync(User(), "kind=existing_tenant_seeking"));
    }

    [Fact]
    public async Task Account_deletion_closes_the_ads_and_blocks_new_ones()
    {
        var owner = User();
        var id = await IdOf(PostAsync(owner, Request()));
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, "/profile/v1/me/deletion", owner.Token)).Status);
        Assert.Equal("archived", (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", owner.Token)).Body.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Others}/{id}", User().Token)).Status);
        Assert.Equal("wanted.account_closing", (await PostAsync(owner, Request())).Body.GetProperty("code").GetString());

        await using var scope = Factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<WantedService>().RemoveAllOfAsync(owner.Subject, CancellationToken.None));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM wanted.wanted_ad WHERE owner_id = '{owner.Subject}'"));
    }

    [Fact]
    public async Task Browse_pages_with_a_cursor_and_rejects_a_bad_one()
    {
        var owner = User();
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            _clock.Now = DatabaseFixture.Now.AddMinutes(i);
            ids.Add(await IdOf(PostAsync(owner, Request())));
        }

        var viewer = User();
        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await SendAsync(HttpMethod.Get, $"{Others}?limit=2{(cursor is null ? string.Empty : "&cursor=" + cursor)}", viewer.Token);
            Assert.True(page.Status == HttpStatusCode.OK, page.Raw);
            Assert.True(page.Body.GetProperty("items").GetArrayLength() <= 2);
            seen.AddRange(page.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            cursor = page.Body.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null && seen.Count < 1000);

        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.All(ids, id => Assert.Contains(id, seen));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{Others}?cursor=not-a-cursor", viewer.Token)).Status);
    }

    [Fact]
    public async Task Bodies_are_read_strictly_and_invisible_characters_are_refused()
    {
        var owner = User();
        var injected = JsonNode.Parse(Request())!.AsObject();
        injected["ownerId"] = Guid.CreateVersion7().ToString();
        var unknown = await PostAsync(owner, injected.ToJsonString());
        Assert.Equal(HttpStatusCode.BadRequest, unknown.Status);
        Assert.Equal("wanted.validation_failed", unknown.Body.GetProperty("code").GetString());

        var wrongType = JsonNode.Parse(Request())!.AsObject();
        wrongType["criteria"]!["groupSize"] = true;
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(owner, wrongType.ToJsonString())).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(owner, "{ not json")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(owner, string.Empty)).Status);

        var huge = await PostAsync(owner, Request(description: new string('a', 40_000)));
        Assert.True(huge.Status is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge, huge.Raw);

        // A phone number hidden by zero-width spaces, and a bidirectional override (T-25).
        var hidden = await PostAsync(owner, Request(description: "Call 9\u200B1\u200B2\u200B3 4567 please"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, hidden.Status);
        Assert.Equal("wanted.description_invalid", hidden.Body.GetProperty("code").GetString());
        Assert.Equal("wanted.description_invalid", (await PostAsync(owner, Request(description: "Quiet \u202Etenant"))).Body.GetProperty("code").GetString());

        var id = await IdOf(PostAsync(owner, Request()));
        var repost = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", owner.Token, "{\"moveIn\":\"2027-02-01\",\"price\":1}");
        Assert.Equal(HttpStatusCode.BadRequest, repost.Status);
    }

    [Fact]
    public async Task Text_naming_a_protected_attribute_waits_for_a_moderator()
    {
        var owner = User();
        var posted = await PostAsync(owner, Request(description: "Looking for a Chinese flatmate, female preferred."));
        Assert.Equal(HttpStatusCode.Created, posted.Status);
        Assert.Equal("pending_review", posted.Body.GetProperty("state").GetString());
        Assert.Equal(["protected_attribute_in_text"], Strings(posted.Body.GetProperty("reviewReasons")));

        // Whole words only: "management" contains "age" but is not flagged.
        var clean = await PostAsync(User(), Request(description: "Works in property management, quiet and tidy."));
        Assert.Equal("active", clean.Body.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Text_with_a_name_waits_for_a_moderator()
    {
        var posted = await PostAsync(User(), Request(description: "I am a nurse. My name is Hnin."));
        Assert.Equal("pending_review", posted.Body.GetProperty("state").GetString());
        Assert.Equal(["name_in_text"], Strings(posted.Body.GetProperty("reviewReasons")));
    }

    [Fact]
    public async Task Text_with_an_offensive_word_waits_for_a_moderator()
    {
        var posted = await PostAsync(User(), Request(description: "No bitches please."));
        Assert.Equal("pending_review", posted.Body.GetProperty("state").GetString());
        Assert.Equal(["offensive_word_in_text"], Strings(posted.Body.GetProperty("reviewReasons")));
    }

    [Fact]
    public async Task Other_users_cannot_act_on_an_ad_and_resubmitting_respects_the_open_ads_limit()
    {
        var owner = User();
        var flagged = await IdOf(PostAsync(owner, Request(description: "WhatsApp me at 9123 4567.")));
        var stranger = User();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Mine}/{flagged}", stranger.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Mine}/{flagged}/archive", stranger.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"{Mine}/{flagged}", stranger.Token)).Status);
        var edit = JsonNode.Parse(Request())!.AsObject();
        edit["version"] = 1;
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Put, $"{Mine}/{flagged}", stranger.Token, edit.ToJsonString())).Status);

        var self = TestTokens.Admin(owner.Subject, ["user", "moderator"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{flagged}/reject", self, """{ "reason": "misleading" }""")).Status);
        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{flagged}/reject", moderator, """{ "reason": "misleading" }""")).Status);

        var open = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            open.Add(await IdOf(PostAsync(owner, Request())));
        }

        var resubmit = await SendAsync(HttpMethod.Post, $"{Mine}/{flagged}/resubmit", owner.Token);
        Assert.Equal(HttpStatusCode.Conflict, resubmit.Status);
        Assert.Equal("wanted.open_ads_limit", resubmit.Body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"{Mine}/{open[0]}/archive", owner.Token)).Status);
        var unverified = TestTokens.Create(owner.Subject, emailVerified: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"{Mine}/{flagged}/resubmit", unverified)).Status);
        resubmit = await SendAsync(HttpMethod.Post, $"{Mine}/{flagged}/resubmit", owner.Token);
        Assert.Equal(HttpStatusCode.OK, resubmit.Status);
        Assert.Equal("pending_review", resubmit.Body.GetProperty("state").GetString());
    }

    private static List<string?> Strings(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString())];

    private static Caller User()
    {
        var subject = Guid.CreateVersion7();
        return new Caller(subject, TestTokens.Create(subject, emailVerified: true));
    }

    private static string Request(
        string kind = "room_wanted", decimal budget = 900, string basis = "per_room", int[]? stations = null, string[]? lines = null, int? distance = null, string[]? rooms = null,
        int groupSize = 1, string moveIn = "2027-02-01", string description = "Quiet nurse, non-smoker, looking for a common room.", string[]? lifestyle = null,
        int[]? amenities = null, long? version = null, int[]? areas = null) =>
        JsonSerializer.Serialize(new
        {
            version,
            kind,
            criteria = new
            {
                stationIds = stations ?? [],
                lineCodes = lines ?? [],
                maxDistanceM = distance,
                budget = new { max = budget, basis },
                roomTypes = rooms ?? [],
                groupSize,
                moveIn,
                flexibleDays = 7,
                preferredAmenityIds = amenities,
                areaIds = areas,
            },
            lifestyle = new { aboutMe = lifestyle ?? ["works_night_shifts"], lookingFor = QuietHome },
            description = new { en = description },
            contactChannels = InAppChat,
        });

    private static string TenantRequest(Guid listingId) =>
        JsonSerializer.Serialize(new
        {
            kind = "existing_tenant_seeking",
            linkedListingId = listingId,
            lifestyle = new { aboutMe = Tidy, lookingFor = NonSmoking },
            description = new { en = "Looking for a flatmate for the common room in our flat." },
            contactChannels = InAppChat,
        });

    private static async Task<Guid> IdOf(Task<(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl)> posted)
    {
        var result = await posted;
        Assert.True(result.Status == HttpStatusCode.Created, result.Raw);
        return result.Body.GetProperty("ad").GetProperty("id").GetGuid();
    }

    private Task<(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl)> PostAsync(Caller caller, string json) =>
        SendAsync(HttpMethod.Post, Mine, caller.Token, json);

    private async Task<List<Guid>> BrowseAllAsync(Caller viewer, string query)
    {
        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await SendAsync(HttpMethod.Get, $"{Others}?{query}{(cursor is null ? string.Empty : "&cursor=" + cursor)}", viewer.Token);
            Assert.True(page.Status == HttpStatusCode.OK, page.Raw);
            seen.AddRange(page.Body.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            cursor = page.Body.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null && seen.Count < 2000);

        return seen;
    }

    private Task<int> AreaIdAsync(string key) => db.ScalarAsync<int>("admin", $"SELECT id FROM location.area WHERE key = '{key}'");

    private async Task<int> StationIdAsync()
    {
        var lookup = await SendAsync(HttpMethod.Get, "/location/v1/postal-codes/990002", TestTokens.Create(Guid.CreateVersion7()));
        Assert.True(lookup.Status == HttpStatusCode.OK, lookup.Raw);
        return lookup.Body.GetProperty("nearbyStations")[0].GetProperty("stationId").GetInt32();
    }

    private async Task<(Caller Advertiser, Guid ListingId, decimal Price)> PublishedListingAsync()
    {
        var advertiser = User();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", advertiser.Token, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", advertiser.Token, """{ "version": 1 }""")).Status);
        var price = Interlocked.Increment(ref _price);
        var data = JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = $"#09-{price}",
            property = new { propertyType = "hdb", flatType = "four_room", ownerStaying = "yes" },
            rooms = new object[] { new { roomType = "common", bathroomType = "shared", maxOccupancy = 1 } },
            offer = new
            {
                arrangement = "whole_room",
                roomIndexes = FirstRoom,
                priceAmount = price,
                priceBasis = "per_room",
                deposit = new { status = "required", months = 1 },
                agentFee = new { status = "none" },
                utilities = new { status = "included" },
                maxOccupancy = 1,
                availableFrom = "2027-01-15",
                minLeaseMonths = 6,
            },
            text = new { titleEn = "Common room near the MRT", descriptionEn = "Bright common room, shared bathroom, near the station." },
            contactChannels = InAppChat,
        });
        var created = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, $$"""{ "data": {{data}} }""");
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{created.Body.GetProperty("id").GetGuid()}/publish", advertiser.Token, """{ "version": 1 }""");
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        Assert.Equal("active", published.Body.GetProperty("state").GetString());
        return (advertiser, published.Body.GetProperty("listingId").GetGuid(), price);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl)> SendAsync(HttpMethod method, string path, string? token, string? json = null)
    {
        using var client = Factory.CreateClient();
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
        var body = raw.Length == 0 || !raw.StartsWith('{') ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return (response.StatusCode, body, raw, response.Headers.CacheControl?.ToString() ?? string.Empty);
    }

    private sealed record Caller(Guid Subject, string Token);

    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Postgres:Host"] = db.Host,
                ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Postgres:Database"] = "shweeain",
                ["Postgres:Username"] = "shweeain_core",
                ["Postgres:Password"] = db.PasswordOf("shweeain_core"),
                ["RabbitMq:Host"] = "127.0.0.1",
                ["RabbitMq:Port"] = "1",
                ["RabbitMq:VirtualHost"] = "/",
                ["RabbitMq:Username"] = "unused",
                ["RabbitMq:Password"] = "unused",
                ["ListingOutbox:Enabled"] = "false",
                ["ProfileOutbox:Enabled"] = "false",
                ["Profile:TermsVersion"] = "0",
                ["WantedOutbox:Enabled"] = "false",
                ["MessagingOutbox:Enabled"] = "false",
                ["Notifications:ConsumerEnabled"] = "false",
                ["AdminEvents:ConsumerEnabled"] = "false",
                ["Notifications:DispatcherEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["Listing:MaintenanceEnabled"] = "false",
                ["Listing:ReviewFirstListing"] = "false",
                ["Listing:StatsFlushSeconds"] = "3600",
                ["Media:CleanupEnabled"] = "false",
                ["Wanted:MaintenanceEnabled"] = "false",
                ["ListingRateLimits:DraftWritesPerMinute"] = "1000",
                ["ListingRateLimits:PublishesPerHour"] = "1000",
                ["WantedRateLimits:ReadsPerMinute"] = "1000",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
