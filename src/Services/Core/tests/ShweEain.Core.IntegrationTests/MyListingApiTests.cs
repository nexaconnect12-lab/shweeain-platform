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
using Microsoft.Extensions.Logging.Abstractions;
using ShweEain.Core.Api.Notifications;
using ShweEain.Listing.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// My Ads through the real Core.Api host (FR-LST-07…10, Phase 14): the list with allowed commands, edits of live
/// listings (held for review when risky), lifecycle commands, repost, delete, history, statistics, the expiry reminder
/// and one property per home (K-97).
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class MyListingApiTests(DatabaseFixture db) : IDisposable
{
    private const string Mine = "/listings/v1/my-listings";
    private static readonly string[] InAppChat = ["in_app_chat"];
    private static readonly int[] FirstRoom = [0];
    private static int _price = 1_300;

    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock);

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task My_ads_lists_only_the_advertisers_own_listings_with_what_they_may_do()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, Mine, null)).Status);

        var (token, id) = await PublishedAsync();
        var list = await SendAsync(HttpMethod.Get, Mine, token);
        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.Equal("no-store", list.CacheControl);
        var item = Assert.Single(list.Body.GetProperty("items").EnumerateArray());
        Assert.Equal(id, item.GetProperty("id").GetGuid());
        Assert.Equal("active", item.GetProperty("state").GetString());
        Assert.Equal("SGD", item.GetProperty("price").GetProperty("currency").GetString());
        Assert.Equal(["edit", "pause", "mark_rented", "confirm_availability"], Strings(item.GetProperty("commands")));
        Assert.False(item.GetProperty("expiresSoon").GetBoolean());

        var detail = await SendAsync(HttpMethod.Get, $"{Mine}/{id}", token);
        Assert.Equal("#12-345", detail.Body.GetProperty("data").GetProperty("unitNumber").GetString());
        // K-33/K-42: rounding applies to public surfaces only. The advertiser still sees the exact home (postal code,
        // which fixes the building point, and unit), and the Listing module keeps the exact building point.
        Assert.Equal("990002", detail.Body.GetProperty("data").GetProperty("postalCode").GetString());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"""
            SELECT count(*) FROM listing.listing l JOIN listing.property p ON p.id = l.property_id
            JOIN location.postal_lookup a ON a.country_code = p.country_code AND a.postal_code = '990002'
            WHERE l.id = '{id}' AND ST_Equals(p.public_point::geometry, a.location::geometry)
            """));
        Assert.Equal("whole_room", detail.Body.GetProperty("data").GetProperty("offer").GetProperty("arrangement").GetString());

        var other = await AdvertiserAsync();
        Assert.Empty((await SendAsync(HttpMethod.Get, Mine, other)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", other)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/pause", other)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Mine}/{id}/history", other)).Status);
    }

    [Fact]
    public async Task A_clean_edit_of_a_live_listing_goes_live_at_once_and_is_version_checked()
    {
        var (token, id) = await PublishedAsync();
        var (version, data) = await LoadAsync(token, id);
        data["offer"]!["priceAmount"] = 1_111;
        data["text"]!["descriptionEn"] = "Bright common room, newly painted.";

        var edited = await EditAsync(token, id, version, data);
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        Assert.False(edited.Body.GetProperty("heldForReview").GetBoolean(), edited.Raw);
        Assert.Equal("active", edited.Body.GetProperty("listing").GetProperty("listing").GetProperty("state").GetString());
        Assert.Equal(1_111m, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body.GetProperty("price").GetProperty("amount").GetDecimal());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.price_changed'"));

        var stale = await EditAsync(token, id, version, data);
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Equal("listing.concurrent_change", stale.Body.GetProperty("code").GetString());

        (version, data) = await LoadAsync(token, id);
        data["offer"]!["arrangement"] = "bed_space";
        Assert.Equal("listing.offer_identity_locked", (await EditAsync(token, id, version, data)).Body.GetProperty("code").GetString());

        var history = await SendAsync(HttpMethod.Get, $"{Mine}/{id}/history", token);
        var latest = history.Body.GetProperty("items")[0];
        Assert.Equal("edited", latest.GetProperty("action").GetString());
        Assert.Equal(["price", "text"], Strings(latest.GetProperty("changes")));
        Assert.Equal(1_111m, latest.GetProperty("priceAmount").GetDecimal());
        Assert.Equal("submitted", history.Body.GetProperty("items")[1].GetProperty("action").GetString());
    }

    [Fact]
    public async Task An_edit_adding_an_offensive_word_hides_the_listing_until_a_moderator_looks()
    {
        var (token, id) = await PublishedAsync();
        var (version, data) = await LoadAsync(token, id);
        data["text"]!["descriptionEn"] = "No bitches please.";
        var edited = await EditAsync(token, id, version, data);
        Assert.True(edited.Body.GetProperty("heldForReview").GetBoolean(), edited.Raw);
        Assert.Contains("offensive_word_in_text", Strings(edited.Body.GetProperty("reviewReasons")));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
    }

    [Fact]
    public async Task An_edit_adding_contact_details_hides_the_listing_until_a_moderator_approves_it_keeping_its_expiry()
    {
        var (token, id) = await PublishedAsync();
        var expiresAt = await db.ScalarAsync<DateTime>("admin", $"SELECT expires_at FROM listing.listing WHERE id = '{id}'");
        var (version, data) = await LoadAsync(token, id);
        data["text"]!["descriptionEn"] = "Message me on WhatsApp 9123 4567.";

        var edited = await EditAsync(token, id, version, data);
        Assert.True(edited.Body.GetProperty("heldForReview").GetBoolean(), edited.Raw);
        Assert.Contains("contact_details_in_text", Strings(edited.Body.GetProperty("reviewReasons")));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.held_for_review'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.updated'"));

        _clock.Now = DatabaseFixture.Now.AddDays(3);
        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{id}/approve", moderator)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
        Assert.Equal(expiresAt, await db.ScalarAsync<DateTime>("admin", $"SELECT expires_at FROM listing.listing WHERE id = '{id}'"));
    }

    [Fact]
    public async Task A_rejected_edit_is_corrected_and_resubmitted_for_review()
    {
        var (token, id) = await PublishedAsync();
        var (version, data) = await LoadAsync(token, id);
        data["text"]!["descriptionEn"] = "See www.example.com/room for more.";
        await EditAsync(token, id, version, data);
        var moderator = TestTokens.Admin(Guid.CreateVersion7());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{id}/reject", moderator, """{ "reason": "misleading" }""")).Status);

        var rejected = await SendAsync(HttpMethod.Get, $"{Mine}/{id}", token);
        Assert.Equal("rejected", rejected.Body.GetProperty("listing").GetProperty("state").GetString());
        Assert.Contains("link_in_text", Strings(rejected.Body.GetProperty("listing").GetProperty("reviewReasons")));
        Assert.Contains("resubmit", Strings(rejected.Body.GetProperty("listing").GetProperty("commands")));

        (version, data) = await LoadAsync(token, id);
        data["text"]!["descriptionEn"] = "Bright common room near the station.";
        Assert.Equal(HttpStatusCode.OK, (await EditAsync(token, id, version, data)).Status);
        var resubmitted = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/resubmit", token);
        Assert.Equal(HttpStatusCode.OK, resubmitted.Status);
        Assert.Equal("pending_review", resubmitted.Body.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Whom_the_room_is_for_is_unknown_until_said_and_can_be_changed_and_taken_back()
    {
        var (token, id) = await PublishedAsync();
        async Task<string?> PublicAsync() =>
            (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body.GetProperty("houseRules").GetProperty("forGender").GetString();

        Assert.Equal("unknown", await PublicAsync());
        foreach (var value in new[] { "male", "both", "female", null })
        {
            var (version, data) = await LoadAsync(token, id);
            data["offer"]!["forGender"] = value;
            var edited = await EditAsync(token, id, version, data);
            Assert.True(edited.Status == HttpStatusCode.OK, edited.Raw);
            Assert.False(edited.Body.GetProperty("heldForReview").GetBoolean());
            Assert.Equal(value ?? "unknown", await PublicAsync());
            Assert.Equal(value ?? "unknown", (string?)(await LoadAsync(token, id)).Data["offer"]!["forGender"]);
        }

        var (last, wrong) = await LoadAsync(token, id);
        wrong["offer"]!["forGender"] = "anyone";
        Assert.Equal(HttpStatusCode.BadRequest, (await EditAsync(token, id, last, wrong)).Status);
    }

    [Theory]
    [InlineData("couples", "houseRules.couples", "yes", "no", "perhaps")]
    [InlineData("aircon", "houseRules.aircon", "any_time", "limited_hours", "always")]
    [InlineData("floor", "floorLevel", "low", "high", "12")]
    public async Task Couples_aircon_and_floor_are_unknown_until_said_and_can_be_changed_and_taken_back(string field, string shownAt, string first, string second, string wrong)
    {
        var (token, id) = await PublishedAsync();
        async Task<string?> PublicAsync() =>
            shownAt.Split('.').Aggregate((await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body, (at, name) => at.GetProperty(name)).GetString();

        Assert.Equal("unknown", await PublicAsync());
        foreach (var value in new[] { first, second, null })
        {
            var (version, data) = await LoadAsync(token, id);
            data["offer"]![field] = value;
            var edited = await EditAsync(token, id, version, data);
            Assert.True(edited.Status == HttpStatusCode.OK, edited.Raw);
            Assert.False(edited.Body.GetProperty("heldForReview").GetBoolean());
            Assert.Equal(value ?? "unknown", await PublicAsync());
            Assert.Equal(value ?? "unknown", (string?)(await LoadAsync(token, id)).Data["offer"]![field]);
        }

        var (last, refused) = await LoadAsync(token, id);
        refused["offer"]![field] = wrong;
        Assert.Equal(HttpStatusCode.BadRequest, (await EditAsync(token, id, last, refused)).Status);
    }

    [Fact]
    public async Task Pause_resume_rented_and_repost_with_confirmed_price_and_cooldown()
    {
        var (token, id) = await PublishedAsync();
        var paused = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/pause", token);
        Assert.Equal("paused", paused.Body.GetProperty("state").GetString());
        Assert.Contains("resume", Strings(paused.Body.GetProperty("commands")));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/pause", token)).Status);

        Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/resume", token)).Body.GetProperty("state").GetString());
        var cooldown = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999, "priceBasis": "per_room", "availableFrom": "2027-02-01" }""");
        Assert.Equal(HttpStatusCode.Conflict, cooldown.Status);
        Assert.Equal("listing.repost_cooldown", cooldown.Body.GetProperty("code").GetString());

        Assert.Equal("rented", (await SendAsync(HttpMethod.Post, $"{Mine}/{id}/mark-rented", token)).Body.GetProperty("state").GetString());
        // The page of a rented room can offer others in its area; nothing else of the ad is told, and nothing at all once it is put away.
        var gone = await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null);
        Assert.Equal(HttpStatusCode.Gone, gone.Status);
        Assert.Equal(
            await db.ScalarAsync<int>("admin", "SELECT area_id FROM location.postal_lookup WHERE country_code = 'SG' AND postal_code = '990002'"),
            gone.Body.GetProperty("areaId").GetInt32());
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET state = 'archived' WHERE id = '{id}'");
        Assert.False((await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body.TryGetProperty("areaId", out _));
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET state = 'rented' WHERE id = '{id}'");

        var missing = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999 }""");
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        Assert.True(missing.Body.GetProperty("errors").TryGetProperty("availableFrom", out _), missing.Raw);

        // The cooldown runs from the publication in every state (security review M1).
        var tooSoon = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999, "priceBasis": "per_room", "availableFrom": "2027-02-01" }""");
        Assert.Equal("listing.repost_cooldown", tooSoon.Body.GetProperty("code").GetString());
        _clock.Now = DatabaseFixture.Now.AddHours(25);

        var past = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999, "priceBasis": "per_room", "availableFrom": "2020-01-01" }""");
        Assert.Equal(HttpStatusCode.BadRequest, past.Status);
        Assert.Equal("listing.available_from_out_of_range", past.Body.GetProperty("code").GetString());

        var reposted = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999, "priceBasis": "per_room", "availableFrom": "2027-02-01" }""");
        Assert.Equal(HttpStatusCode.OK, reposted.Status);
        Assert.Equal("active", reposted.Body.GetProperty("state").GetString());
        Assert.Equal(1, reposted.Body.GetProperty("repostCount").GetInt32());
        Assert.Equal(999m, reposted.Body.GetProperty("price").GetProperty("amount").GetDecimal());
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing_repost WHERE listing_id = '{id}'"));
    }

    [Fact]
    public async Task Contact_details_added_while_rented_send_the_repost_to_review_and_reviewed_ads_cannot_be_edited()
    {
        var (token, id) = await PublishedAsync();
        await SendAsync(HttpMethod.Post, $"{Mine}/{id}/mark-rented", token);
        var (version, data) = await LoadAsync(token, id);
        data["text"]!["descriptionEn"] = "Message me on WhatsApp 9123 4567.";
        var edited = await EditAsync(token, id, version, data);
        Assert.True(edited.Body.GetProperty("heldForReview").GetBoolean(), edited.Raw);
        Assert.Equal("rented", edited.Body.GetProperty("listing").GetProperty("listing").GetProperty("state").GetString());

        _clock.Now = DatabaseFixture.Now.AddHours(25);
        var reposted = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/repost", token, """{ "priceAmount": 999, "priceBasis": "per_room", "availableFrom": "2027-02-01" }""");
        Assert.Equal(HttpStatusCode.OK, reposted.Status);
        Assert.Equal("pending_review", reposted.Body.GetProperty("state").GetString());
        Assert.Contains("contact_details_in_text", Strings(reposted.Body.GetProperty("reviewReasons")));
        Assert.DoesNotContain("edit", Strings(reposted.Body.GetProperty("commands")));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);

        (version, data) = await LoadAsync(token, id);
        var underReview = await EditAsync(token, id, version, data);
        Assert.Equal(HttpStatusCode.Conflict, underReview.Status);
        Assert.Equal("listing.invalid_state", underReview.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Deleting_needs_a_hidden_listing_and_removes_it_from_My_Ads_only()
    {
        var (token, id) = await PublishedAsync();
        var active = await SendAsync(HttpMethod.Delete, $"{Mine}/{id}", token);
        Assert.Equal(HttpStatusCode.Conflict, active.Status);
        Assert.Equal("listing.invalid_state", active.Body.GetProperty("code").GetString());

        await SendAsync(HttpMethod.Post, $"{Mine}/{id}/pause", token);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"{Mine}/{id}", token)).Status);
        Assert.Empty((await SendAsync(HttpMethod.Get, Mine, token)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"{Mine}/{id}", token)).Status);
        Assert.Equal("archived", await db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{id}' AND deleted_at IS NOT NULL"));
    }

    [Fact]
    public async Task Views_and_shares_are_counted_per_day_without_the_advertisers_own_views()
    {
        var (token, id) = await PublishedAsync();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", await AdvertiserAsync())).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", token)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/listings/v1/listings/{id}/shares", null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/listings/v1/listings/{Guid.CreateVersion7()}/shares", null)).Status);

        await FlushStatsAsync();
        var stats = await SendAsync(HttpMethod.Get, $"{Mine}/{id}/stats?days=7", token);
        Assert.Equal(HttpStatusCode.OK, stats.Status);
        Assert.Equal(2, stats.Body.GetProperty("totalViews").GetInt32());
        Assert.Equal(1, stats.Body.GetProperty("totalShares").GetInt32());
        Assert.Equal(7, stats.Body.GetProperty("days").GetArrayLength());
        Assert.Equal(2, Assert.Single((await SendAsync(HttpMethod.Get, Mine, token)).Body.GetProperty("items").EnumerateArray()).GetProperty("views30Days").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{Mine}/{id}/stats?days=0", token)).Status);
    }

    [Fact]
    public async Task The_public_ad_has_its_number_and_its_views_once_there_are_enough()
    {
        var (token, id) = await PublishedAsync();
        var (_, other) = await PublishedAsync();
        var number = Assert.Single((await SendAsync(HttpMethod.Get, Mine, token)).Body.GetProperty("items").EnumerateArray()).GetProperty("number").GetInt64();
        Assert.True(number > 100_000);

        await db.ExecuteAsync("admin", $"INSERT INTO listing.listing_daily_stat (listing_id, day, views, shares) VALUES ('{id}', DATE '{DatabaseFixture.Now.AddDays(-40):yyyy-MM-dd}', 9, 0)");
        var few = (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body;
        Assert.Equal(number, few.GetProperty("number").GetInt64());
        Assert.Equal(JsonValueKind.Null, few.GetProperty("views").ValueKind);

        await FlushStatsAsync();
        Assert.Equal(10, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Body.GetProperty("views").GetInt32());

        var another = (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{other}", null)).Body;
        Assert.NotEqual(number, another.GetProperty("number").GetInt64());
        Assert.Equal(JsonValueKind.Null, another.GetProperty("views").ValueKind);
    }

    [Fact]
    public async Task A_push_may_say_of_an_ad_what_the_public_sees()
    {
        var (_, id) = await PublishedAsync();
        await using var scope = Factory.Services.CreateAsyncScope();
        using var answers = new SearchAnswer();
        using var http = new HttpClient(answers) { BaseAddress = new Uri("http://search.test/") };
        NotificationListingDirectory Directory(string web) => new(
            scope.ServiceProvider.GetRequiredService<ListingService>(), http, new DataLinkOptions { WebBaseUrl = web }, NullLogger<NotificationListingDirectory>.Instance);

        var ad = (await Directory("https://web.example.test/").FindAsync(id, withStation: true, CancellationToken.None))!;
        Assert.True(ad.Live);
        Assert.NotNull(ad.Price);
        Assert.Equal("Synthetic Hill", ad.Station);
        Assert.StartsWith($"https://web.example.test/previews/my/{id}.jpg?v=", ad.PictureMy, StringComparison.Ordinal);
        Assert.Null(ad.CoverPhoto);
        var (cover, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET photo_ids = ARRAY['{cover}', '{second}']::uuid[] WHERE id = '{id}'");
        Assert.Equal($"https://web.example.test/photos/{cover}/medium.jpg", (await Directory("https://web.example.test/").FindAsync(id, withStation: false, CancellationToken.None))!.CoverPhoto);
        Assert.Equal($"/search/v1/listings/{id}", answers.Path);

        // Without the search service or a public website the push has fewer details, but it goes out.
        answers.Down = true;
        var plain = (await Directory("http://localhost:3000").FindAsync(id, withStation: true, CancellationToken.None))!;
        Assert.Equal((ad.TitleEn, null, null), (plain.TitleEn, plain.Station, plain.PictureEn));
        Assert.Null(plain.CoverPhoto);

        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET state = 'removed' WHERE id = '{id}'");
        var removed = (await Directory("https://web.example.test").FindAsync(id, withStation: true, CancellationToken.None))!;
        Assert.False(removed.Live);
        Assert.Equal((null, null, null), (removed.Price, removed.Station, removed.PictureEn));
        Assert.Null(removed.CoverPhoto);
        Assert.Null(await Directory("https://web.example.test").FindAsync(Guid.CreateVersion7(), withStation: true, CancellationToken.None));
    }

    private sealed class SearchAnswer : HttpMessageHandler
    {
        public string? Path { get; private set; }

        public bool Down { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            return Down
                ? throw new HttpRequestException("down")
                : Task.FromResult(new HttpResponseMessage { Content = new StringContent("""{ "nearestStation": { "name": { "en": "Synthetic Hill", "my": null } } }""") });
        }
    }

    [Fact]
    public async Task The_expiry_reminder_is_raised_once_and_shown_in_My_Ads()
    {
        var (token, id) = await PublishedAsync();
        // Online until a week after the move-in date (15 January), 36 days after posting.
        _clock.Now = DatabaseFixture.Now.AddDays(33.5);

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var listings = scope.ServiceProvider.GetRequiredService<ListingService>();
            Assert.True(await listings.RemindOfExpiringAsync(CancellationToken.None) >= 1);
            await listings.RemindOfExpiringAsync(CancellationToken.None);
        }

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.expiry_reminder_due'"));
        var payload = await db.ScalarAsync<string>("admin", $"SELECT payload::text FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.expiry_reminder_due'");
        Assert.DoesNotContain("unit", payload, StringComparison.OrdinalIgnoreCase);
        Assert.True(Assert.Single((await SendAsync(HttpMethod.Get, Mine, token)).Body.GetProperty("items").EnumerateArray()).GetProperty("expiresSoon").GetBoolean());
    }

    [Fact]
    public async Task Without_an_answer_whether_the_room_is_still_available_the_ad_is_paused_and_one_tap_brings_it_back()
    {
        var (token, id) = await PublishedAsync();
        // Every ad of the shared database is older by then; only this one is looked at.
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET expires_at = '{DatabaseFixture.Now.AddDays(80):O}' WHERE id = '{id}'");
        async Task RunAsync(double days)
        {
            _clock.Now = DatabaseFixture.Now.AddDays(days);
            await using var scope = Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ListingService>().CheckAvailabilityAsync(CancellationToken.None);
        }

        static bool Asked(JsonElement ad) => ad.TryGetProperty("answerBy", out var by) && by.ValueKind != JsonValueKind.Null;
        async Task<JsonElement> MineAsync() => Assert.Single((await SendAsync(HttpMethod.Get, Mine, token)).Body.GetProperty("items").EnumerateArray());

        await RunAsync(0);
        Assert.False(Asked(await MineAsync()));

        await RunAsync(14.5);
        await RunAsync(15);
        var asked = await MineAsync();
        Assert.Equal("active", asked.GetProperty("state").GetString());
        Assert.Equal(DatabaseFixture.Now.AddDays(21.5), asked.GetProperty("answerBy").GetDateTimeOffset());
        Assert.False(asked.GetProperty("pausedWithoutAnswer").GetBoolean());

        await RunAsync(22);
        var paused = await MineAsync();
        Assert.Equal("paused", paused.GetProperty("state").GetString());
        Assert.True(paused.GetProperty("pausedWithoutAnswer").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
        Assert.Equal("ask,paused", await db.ScalarAsync<string>("admin",
            $"SELECT string_agg(payload->'data'->>'step', ',' ORDER BY id) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.availability_check_due'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.outbox WHERE aggregate_id = '{id}' AND event_type = 'listing.paused'"));

        var back = await SendAsync(HttpMethod.Post, $"{Mine}/{id}/confirm-availability", token);
        Assert.Equal("active", back.Body.GetProperty("state").GetString());
        Assert.False(Asked(back.Body));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{id}", null)).Status);
    }

    [Fact]
    public async Task On_the_move_in_date_the_advertiser_is_asked()
    {
        var (_, id) = await PublishedAsync();
        await db.ExecuteAsync("admin", $"""
            UPDATE listing.listing SET expires_at = '{DatabaseFixture.Now.AddDays(80):O}' WHERE id = '{id}';
            UPDATE listing.rental_offer SET available_from = '{DatabaseFixture.Now.AddDays(6):yyyy-MM-dd}' WHERE listing_id = '{id}';
            """);
        await using var scope = Factory.Services.CreateAsyncScope();
        async Task<bool> AskedAsync(double days)
        {
            _clock.Now = DatabaseFixture.Now.AddDays(days);
            await scope.ServiceProvider.GetRequiredService<ListingService>().CheckAvailabilityAsync(CancellationToken.None);
            return await db.ScalarAsync<bool>("admin", $"SELECT availability_asked_at IS NOT NULL FROM listing.listing WHERE id = '{id}'");
        }

        Assert.False(await AskedAsync(5));
        Assert.True(await AskedAsync(6));
    }

    [Fact]
    public async Task Listings_of_one_home_share_its_property_and_a_different_unit_is_another_home()
    {
        var token = await AdvertiserAsync();
        var first = await PublishAsync(token, Complete());
        var second = await PublishAsync(token, Complete(roomIndex: 1));
        var otherUnit = await PublishAsync(token, Complete(unit: "#12-346"));

        var property = await db.ScalarAsync<Guid>("admin", $"SELECT property_id FROM listing.listing WHERE id = '{first}'");
        Assert.Equal(property, await db.ScalarAsync<Guid>("admin", $"SELECT property_id FROM listing.listing WHERE id = '{second}'"));
        Assert.NotEqual(property, await db.ScalarAsync<Guid>("admin", $"SELECT property_id FROM listing.listing WHERE id = '{otherUnit}'"));

        // The rooms are matched, not copied (code review H2): the home still has its two rooms, and a second ad for a
        // room that is already live is refused.
        Assert.Equal(2L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.room WHERE property_id = '{property}'"));
        var created = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", token, $$"""{ "data": {{Complete()}} }""");
        var again = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{created.Body.GetProperty("id").GetGuid()}/publish", token, """{ "version": 1 }""");
        Assert.Equal(HttpStatusCode.Conflict, again.Status);
        Assert.Equal("listing.offer_already_live", again.Body.GetProperty("code").GetString());
        Assert.Equal(2L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.room WHERE property_id = '{property}'"));
    }

    private static List<string?> Strings(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString())];

    private static int NextPrice() => Interlocked.Increment(ref _price);

    private static string Complete(string unit = "#12-345", int roomIndex = 0) =>
        JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = unit,
            property = new { propertyType = "hdb", flatType = "four_room", ownerStaying = "yes" },
            rooms = new object[] { new { roomType = "common", bathroomType = "shared", maxOccupancy = 1 }, new { roomType = "master", maxOccupancy = 1 } },
            offer = new
            {
                arrangement = "whole_room",
                roomIndexes = roomIndex == 0 ? FirstRoom : [roomIndex],
                priceAmount = NextPrice(),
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

    private async Task<(string Token, Guid Id)> PublishedAsync()
    {
        var token = await AdvertiserAsync();
        return (token, await PublishAsync(token, Complete()));
    }

    private async Task<Guid> PublishAsync(string token, string data)
    {
        var created = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", token, $$"""{ "data": {{data}} }""");
        Assert.True(created.Status == HttpStatusCode.Created, created.Raw);
        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{created.Body.GetProperty("id").GetGuid()}/publish", token, """{ "version": 1 }""");
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        Assert.Equal("active", published.Body.GetProperty("state").GetString());
        return published.Body.GetProperty("listingId").GetGuid();
    }

    private async Task<(long Version, JsonNode Data)> LoadAsync(string token, Guid id)
    {
        var detail = await SendAsync(HttpMethod.Get, $"{Mine}/{id}", token);
        Assert.True(detail.Status == HttpStatusCode.OK, detail.Raw);
        return (detail.Body.GetProperty("listing").GetProperty("version").GetInt64(), JsonNode.Parse(detail.Body.GetProperty("data").GetRawText())!);
    }

    private Task<(HttpStatusCode Status, JsonElement Body, string Raw, string CacheControl)> EditAsync(string token, Guid id, long version, JsonNode data) =>
        SendAsync(HttpMethod.Put, $"{Mine}/{id}", token, new JsonObject { ["version"] = version, ["data"] = data.DeepClone() }.ToJsonString());

    private async Task FlushStatsAsync()
    {
        var recorder = Factory.Services.GetRequiredService<ListingStatsRecorder>();
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ListingService>().SaveStatsAsync(recorder.Drain(), CancellationToken.None);
    }

    private async Task<string> AdvertiserAsync()
    {
        var token = TestTokens.Create(Guid.CreateVersion7(), emailVerified: true);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", token, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", token, """{ "version": 1 }""")).Status);
        return token;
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
                ["ListingRateLimits:DraftWritesPerMinute"] = "1000",
                ["ListingRateLimits:PublishesPerHour"] = "1000",
                ["ListingRateLimits:SharesPerMinute"] = "1000",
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
