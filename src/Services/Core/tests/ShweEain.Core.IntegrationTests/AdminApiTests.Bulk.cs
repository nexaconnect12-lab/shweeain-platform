using System.Net;
using System.Text.Json;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Rejecting several ads of a review queue together (ADR-0026) through the real host.</summary>
public sealed partial class AdminApiTests
{
    private const string HeldText = "Quiet room. WhatsApp me at 9123 4567.";

    [Fact]
    public async Task Several_waiting_listings_are_rejected_each_with_its_own_audit_entry_and_notice()
    {
        var (advertiser, live) = await PublishedListingAsync();
        var (first, second) = (await PublishAsAsync(advertiser, HeldText), await PublishAsAsync(advertiser, HeldText));
        var unknown = Guid.CreateVersion7();
        var moderator = Guid.CreateVersion7();
        var token = TestTokens.Admin(moderator, ["moderator"]);

        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/listings/review", token);
        Assert.Equal(20, queue.Body.GetProperty("bulkLimit").GetInt32());

        // One that is live and one that does not exist do not stop the others; the same ad twice counts once.
        var answer = await SendAsync(HttpMethod.Post, "/admin/v1/listings/reject", token, Reject([first, live, first, unknown, second], note: "Same text three times."));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Raw);
        Assert.Equal("no-store", answer.CacheControl);
        Assert.Equal([(first, null), (live, "listing.invalid_state"), (unknown, "listing.not_found"), (second, null)], Results(answer));

        foreach (var id in new[] { first, second })
        {
            Assert.Equal("rejected", await ListingStateAsync(id));
            Assert.Equal("duplicate|Same text three times.", await db.ScalarAsync<string>("admin",
                $"SELECT reason || '|' || details FROM admin.audit_log WHERE action = 'listing.rejected' AND target_id = '{id}' AND actor_id = '{moderator}'"));
        }

        Assert.Equal("active", await ListingStateAsync(live));
        Assert.Equal(["rejected", "rejected"], await DecisionsAsync(advertiser));
        Assert.Equal([(first, "listing.invalid_state")], Results(await SendAsync(HttpMethod.Post, "/admin/v1/listings/reject", token, Reject([first]))));
        Assert.True((await SendAsync(HttpMethod.Post, "/admin/v1/audit/verify", TestTokens.Admin(Guid.CreateVersion7(), ["admin"]))).Body.GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Rejecting_several_needs_the_permission_a_reason_and_no_more_ads_than_the_limit()
    {
        _settings["Admin:BulkLimit"] = "2";
        var (advertiser, _) = await PublishedListingAsync();
        var held = await PublishAsAsync(advertiser, HeldText);
        var token = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        const string Path = "/admin/v1/listings/reject";

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, Path, null, Reject([held]))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, Path, advertiser.Token, Reject([held]))).Status);
        foreach (var kind in new[] { "listings", "wanted" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/admin/v1/{kind}/reject", TestTokens.Admin(Guid.CreateVersion7(), ["support"]), Reject([held]))).Status);
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, $"/admin/v1/{kind}/reject", token, Reject([]))).Status);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Path, token, Reject([held, Guid.CreateVersion7(), Guid.CreateVersion7()]))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Path, token, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Path, token, Reject([held], reason: "because"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, Path, token, $$"""{ "ids": ["{{held}}"], "reason": "scam", "approve": true }""")).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(HttpMethod.Post, Path, token, Reject([held], note: new string('x', 1001)))).Status);

        // Not one's own ad, also not among others.
        var own = TestTokens.Admin(advertiser.Subject, ["moderator"]);
        Assert.Equal([(held, "listing.own_listing")], Results(await SendAsync(HttpMethod.Post, Path, own, Reject([held]))));
        Assert.Equal("pending_review", await ListingStateAsync(held));
    }

    [Fact]
    public async Task Several_waiting_room_requests_are_rejected_but_not_the_moderators_own()
    {
        var (seeker, moderator) = (User(), User());
        var (first, second, own) = (await HeldRequestAsync(seeker), await HeldRequestAsync(seeker), await HeldRequestAsync(moderator));
        var token = TestTokens.Admin(moderator.Subject, ["moderator"]);
        Assert.Equal(20, (await SendAsync(HttpMethod.Get, "/admin/v1/wanted/review", token)).Body.GetProperty("bulkLimit").GetInt32());

        var answer = await SendAsync(HttpMethod.Post, "/admin/v1/wanted/reject", token, Reject([first, own, second]));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Raw);
        Assert.Equal([(first, null), (own, "wanted.own_ad"), (second, null)], Results(answer));
        Assert.Equal(2L, await CountAsync("admin.audit_log", $"action = 'wanted.rejected' AND target_id IN ('{first}', '{second}')"));
        Assert.Equal(["rejected", "rejected"], await DecisionsAsync(seeker));
        Assert.Empty(await DecisionsAsync(moderator));
    }

    [Fact]
    public async Task After_a_failure_the_remaining_ads_are_left_alone_and_the_answer_says_so()
    {
        var (advertiser, _) = await PublishedListingAsync();
        var (first, second) = (await PublishAsAsync(advertiser, HeldText), await PublishAsAsync(advertiser, HeldText));
        var token = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        await db.ExecuteAsync("admin", "REVOKE INSERT ON admin.audit_log FROM shweeain_core");
        try
        {
            var answer = await SendAsync(HttpMethod.Post, "/admin/v1/listings/reject", token, Reject([first, second]));
            Assert.Equal([(first, "admin.not_completed"), (second, "admin.not_completed")], Results(answer));
        }
        finally
        {
            await db.ExecuteAsync("admin", "GRANT INSERT ON admin.audit_log TO shweeain_core");
        }

        Assert.Equal("pending_review", await ListingStateAsync(second));
        Assert.Equal([(second, null)], Results(await SendAsync(HttpMethod.Post, "/admin/v1/listings/reject", token, Reject([second]))));
    }

    private static string Reject(Guid[] ids, string reason = "duplicate", string? note = null) => JsonSerializer.Serialize(new { ids, reason, note });

    private static List<(Guid, string?)> Results(Response answer) =>
        [.. answer.Body.GetProperty("results").EnumerateArray().Select(r => (r.GetProperty("id").GetGuid(), r.GetProperty("code").GetString()))];

    private Task<string> ListingStateAsync(Guid id) => db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{id}'")!;

    private async Task<Guid> HeldRequestAsync(Caller owner)
    {
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", owner.Token, WantedRequest().Replace("Quiet nurse", "Female preferred, quiet nurse", StringComparison.Ordinal));
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        Assert.Equal("pending_review", posted.Body.GetProperty("state").GetString());
        return posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
    }
}
