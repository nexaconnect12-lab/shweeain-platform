using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Listing.Application;
using ShweEain.Testing;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The ad rules in the portal (K-144, ADR-0023): who may change them, what is accepted, and that they apply at once.</summary>
public sealed partial class AdminApiTests
{
    private const string AdRulesPath = "/admin/v1/settings/ad-rules";

    [Fact]
    public async Task Only_admins_see_and_change_the_ad_rules()
    {
        foreach (var token in new[] { TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]), TestTokens.Admin(Guid.CreateVersion7(), ["support"]), TestTokens.Create(Guid.CreateVersion7(), ["user", "admin"]) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, AdRulesPath, token)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, AdRulesPath, token, "{}")).Status);
        }

        var super = await SendAsync(HttpMethod.Get, AdRulesPath, TestTokens.Admin(Guid.CreateVersion7(), ["super_admin"]));
        Assert.Equal(HttpStatusCode.OK, super.Status);

        // Nothing saved yet: the configured rules.
        Assert.Equal(0, super.Body.GetProperty("revision").GetInt64());
        Assert.Equal(JsonValueKind.Null, super.Body.GetProperty("changedAt").ValueKind);
        Assert.Equal(30, super.Body.GetProperty("listing").GetProperty("validityDays").GetInt32());
        Assert.False(super.Body.GetProperty("listing").GetProperty("reviewFirstAd").GetBoolean()); // off in these tests
        Assert.Equal(90, super.Body.GetProperty("limits").GetProperty("validityDays").GetProperty("max").GetInt32());
    }

    [Theory]
    [InlineData("listing", "validityDays", "91", "settings.out_of_range")]
    [InlineData("listing", "repostHours", "0", "settings.out_of_range")]
    [InlineData("listing", "maxPhotos", "31", "settings.out_of_range")]
    [InlineData("wanted", "maxOpenAds", "0", "settings.out_of_range")]
    [InlineData("listing", "review", "\"off\"", "settings.review_required")]
    [InlineData("wanted", "review", "\"off\"", "settings.review_required")]
    [InlineData("listing", "checkDays", "61", "settings.out_of_range")]
    [InlineData("wanted", "maxDays", "20", "settings.max_days_too_short")]
    [InlineData("listing", "answerDays", "null", null)]
    [InlineData("listing", "maxPhotos", "null", null)]
    [InlineData("listing", "review", "\"none\"", null)]
    [InlineData("listing", "unknown", "1", null)]
    public async Task Rules_outside_the_limits_or_without_review_are_refused(string part, string name, string value, string? code)
    {
        var refused = await SendAsync(HttpMethod.Post, AdRulesPath, Admin, await RulesAsync((part, name, value)));
        Assert.Equal(code is null ? HttpStatusCode.BadRequest : HttpStatusCode.UnprocessableEntity, refused.Status);
        if (code is not null)
        {
            Assert.Equal(code, refused.Body.GetProperty("code").GetString());
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM admin.ad_rules"));
    }

    [Fact]
    public async Task The_reminder_must_fall_inside_the_time_online() =>
        Assert.Equal("settings.reminder_too_long", (await SendAsync(HttpMethod.Post, AdRulesPath, Admin,
            await RulesAsync(("listing", "validityDays", "7"), ("listing", "reminderDays", "7")))).Body.GetProperty("code").GetString());

    [Fact]
    public async Task Saved_rules_apply_at_once_to_new_ads_are_audited_and_reach_other_instances()
    {
        try
        {
            var (advertiser, before) = await PublishedListingAsync();
            Assert.Equal(12, (await SendAsync(HttpMethod.Get, "/listings/v1/limits", null)).Body.GetProperty("maxPhotos").GetInt32());

            // Saving the same values records nothing.
            var unchanged = await SendAsync(HttpMethod.Post, AdRulesPath, Admin, await RulesAsync());
            Assert.Equal(JsonValueKind.Null, unchanged.Body.GetProperty("summary").ValueKind);

            var first = await RulesAsync(("listing", "validityDays", "45"), ("listing", "maxPhotos", "2"), ("listing", "maxDrafts", "1"), ("wanted", "validityDays", "14"), ("wanted", "maxOpenAds", "1"));
            var saved = await SendAsync(HttpMethod.Post, AdRulesPath, Admin, first);
            Assert.True(saved.Status == HttpStatusCode.OK, saved.Raw);
            const string Summary = "room ads, days online: 30 → 45; room ads, drafts: 10 → 1; room ads, photos: 12 → 2; Room Wanted ads, days online: 30 → 14; Room Wanted ads, open ads: 3 → 1";
            Assert.Equal(Summary, saved.Body.GetProperty("summary").GetString());
            var audit = (await SendAsync(HttpMethod.Get, "/admin/v1/audit?target=ad_rules", Admin)).Body.GetProperty("items").EnumerateArray()
                .Single(a => a.GetProperty("details").GetString() == Summary); // other tests save rules too
            Assert.Equal(("settings.ad_rules_changed", Summary), (audit.GetProperty("action").GetString(), audit.GetProperty("details").GetString()));

            // A save based on the older version is refused.
            Assert.Equal((HttpStatusCode.Conflict, "settings.changed"), await SendAsync(HttpMethod.Post, AdRulesPath, Admin, first) is var late ? (late.Status, late.Body.GetProperty("code").GetString()) : default);

            // Ads that are online keep their end date; new ones get the new rules.
            var after = await PublishAsAsync(advertiser);
            Assert.Equal(30, await DaysOnlineAsync("listing.listing", before));
            Assert.Equal(45, await DaysOnlineAsync("listing.listing", after));
            Assert.Equal(2, (await SendAsync(HttpMethod.Get, "/listings/v1/limits", null)).Body.GetProperty("maxPhotos").GetInt32());

            // A draft with more photos can still be saved, but not published, and there is room for one draft only.
            var photos = string.Join(',', Enumerable.Range(0, 3).Select(_ => $"\"{Guid.CreateVersion7()}\""));
            var draft = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, $$"""{ "data": {{DraftJson(photos)}} }""");
            Assert.True(draft.Status == HttpStatusCode.Created, draft.Raw);
            var check = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{draft.Body.GetProperty("id").GetGuid()}/check", advertiser.Token);
            Assert.Equal("listing.photos_invalid", check.Body.GetProperty("problems").EnumerateArray().Single().GetProperty("code").GetString());
            Assert.Equal("listing.draft_limit", (await SendAsync(HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, """{ "data": {} }""")).Body.GetProperty("code").GetString());

            var wanted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", advertiser.Token, WantedRequest(moveIn: "2026-12-20"));
            Assert.True(wanted.Status == HttpStatusCode.Created, wanted.Raw);
            Assert.Equal(14, await DaysOnlineAsync("wanted.wanted_ad", wanted.Body.GetProperty("ad").GetProperty("id").GetGuid()));
            Assert.Equal("wanted.open_ads_limit", (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", advertiser.Token, WantedRequest())).Body.GetProperty("code").GetString());

            // "Every ad" sends the next one to a moderator.
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, AdRulesPath, Admin, await RulesAsync(("listing", "review", "\"all\"")))).Status);
            Assert.Equal("pending_review", await db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{(await PublishedListingAsync()).Item2}'"));

            // Another instance (or this one after a restart) reads the saved rules, not its configuration, and is ready only then.
            using var other = new ApiFactory(db, _clock, _identity, _saved, _storage, _settings);
            using var client = other.CreateClient();
            var maxPhotos = 0;
            for (var i = 0; i < 100 && maxPhotos != 2; i++)
            {
                await Task.Delay(100);
                using var limits = JsonDocument.Parse(await client.GetStringAsync(new Uri("/listings/v1/limits", UriKind.Relative)));
                maxPhotos = limits.RootElement.GetProperty("maxPhotos").GetInt32();
            }

            Assert.Equal(2, maxPhotos);
            Assert.Contains("\"ad-rules\",\"status\":\"Healthy\"", await (await client.GetAsync(new Uri("/health/ready", UriKind.Relative))).Content.ReadAsStringAsync(), StringComparison.Ordinal);

            // The runtime role can only add versions.
            foreach (var sql in new[] { "UPDATE admin.ad_rules SET listing_max_photos = 30", "DELETE FROM admin.ad_rules" })
            {
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", sql))).SqlState);
            }
        }
        finally
        {
            // The database is shared by all test classes; the others rely on the configured rules.
            await db.ExecuteAsync("admin", "DELETE FROM admin.ad_rules");
        }
    }

    [Fact]
    public async Task The_days_around_the_move_in_date_and_of_the_question_can_be_changed()
    {
        try
        {
            var current = (await SendAsync(HttpMethod.Get, AdRulesPath, Admin)).Body;
            Assert.Equal((7, 90, 14, 7), (Days(current, "listing", "daysAfterMoveIn"), Days(current, "listing", "maxDays"), Days(current, "listing", "checkDays"), Days(current, "listing", "answerDays")));
            Assert.Equal((7, 90), (Days(current, "wanted", "daysAfterMoveIn"), Days(current, "wanted", "maxDays")));
            var saved = await SendAsync(HttpMethod.Post, AdRulesPath, Admin, await RulesAsync(
                ("listing", "daysAfterMoveIn", "3"), ("listing", "maxDays", "40"), ("listing", "checkDays", "0"), ("listing", "answerDays", "5"), ("wanted", "daysAfterMoveIn", "4"), ("wanted", "maxDays", "50")));
            Assert.True(saved.Status == HttpStatusCode.OK, saved.Raw);
            await using (var scope = Factory.Services.CreateAsyncScope())
            {
                var listing = scope.ServiceProvider.GetRequiredService<ListingOptions>();
                Assert.Equal((3, 40, 5), (listing.DaysAfterMoveIn, listing.MaxValidityDays, listing.AvailabilityAnswerDays));
                Assert.Null(listing.AvailabilityCheck);
                var wanted = scope.ServiceProvider.GetRequiredService<WantedOptions>();
                Assert.Equal((4, 50), (wanted.DaysAfterMoveIn, wanted.MaxValidityDays));
            }

            current = (await SendAsync(HttpMethod.Get, AdRulesPath, Admin)).Body;
            Assert.Equal((3, 40, 0, 5), (Days(current, "listing", "daysAfterMoveIn"), Days(current, "listing", "maxDays"), Days(current, "listing", "checkDays"), Days(current, "listing", "answerDays")));

            // A service from before these rules, still running during an update, saves without them: the values until now.
            await db.ExecuteAsync("shweeain_core", """
                INSERT INTO admin.ad_rules (changed_by, changed_at, listing_validity_days, listing_repost_hours, listing_reminder_days, listing_review, listing_review_first, listing_max_drafts,
                  listing_max_photos, wanted_validity_days, wanted_repost_hours, wanted_review, wanted_max_open_ads)
                VALUES (gen_random_uuid(), now(), 90, 24, 3, 'flagged', true, 10, 12, 30, 24, 'flagged', 3)
                """);
            Assert.Equal("7 90 14 7 7 90", await db.ScalarAsync<string>("admin", """
                SELECT concat_ws(' ', listing_days_after_move_in, listing_max_validity_days, listing_check_days, listing_answer_days, wanted_days_after_move_in, wanted_max_validity_days)
                FROM admin.ad_rules ORDER BY id DESC LIMIT 1
                """));
        }
        finally
        {
            await db.ExecuteAsync("admin", "DELETE FROM admin.ad_rules");
        }

        static int Days(JsonElement rules, string part, string name) => rules.GetProperty(part).GetProperty(name).GetInt32();
    }

    private Task<int> DaysOnlineAsync(string table, Guid id) =>
        db.ScalarAsync<int>("admin", $"SELECT round(extract(epoch FROM expires_at - published_at) / 86400)::int FROM {table} WHERE id = '{id}'");

    /// <summary>The current rules as a request, with some values replaced.</summary>
    private async Task<string> RulesAsync(params (string Part, string Name, string Json)[] changes)
    {
        var current = JsonNode.Parse((await SendAsync(HttpMethod.Get, AdRulesPath, Admin)).Raw)!;
        var body = new JsonObject { ["revision"] = current["revision"]!.DeepClone(), ["listing"] = current["listing"]!.DeepClone(), ["wanted"] = current["wanted"]!.DeepClone() };
        foreach (var (part, name, json) in changes)
        {
            body[part]![name] = JsonNode.Parse(json);
        }

        return body.ToJsonString();
    }
}
