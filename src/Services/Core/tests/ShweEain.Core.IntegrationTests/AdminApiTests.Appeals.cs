using System.Net;
using System.Text;
using System.Text.Json;
using Npgsql;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Appeals against removed ads and suspensions (ADR-0025) through the real host.</summary>
public sealed partial class AdminApiTests
{
    private const string Explanation = """{ "explanation": "ဒါက ကျွန်တော့် အိမ်ပါ။ Please look again." }""";

    [Fact]
    public async Task The_owner_of_a_removed_listing_appeals_once_and_another_moderator_brings_it_back_paused()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var path = $"/appeals/v1/listings/{listingId}";
        var (first, second) = (TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]), TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]));

        Assert.Equal("appeal.subject_not_found", (await SendAsync(HttpMethod.Get, path, advertiser.Token)).Body.GetProperty("code").GetString()); // not removed
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", first, """{ "reason": "scam", "note": "internal words" }""")).Status);

        var state = await SendAsync(HttpMethod.Get, path, advertiser.Token);
        Assert.Equal(("scam", true, "no-store"), (state.Body.GetProperty("reason").GetString(), state.Body.GetProperty("canAppeal").GetBoolean(), state.CacheControl));
        Assert.Equal(TimeSpan.FromDays(30), state.Body.GetProperty("appealUntil").GetDateTimeOffset() - state.Body.GetProperty("removedAt").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, path, null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, path, User().Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, path, User().Token, Explanation)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, path, first, Explanation)).Status); // a portal token is no member token
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, path, advertiser.Token, """{ "explanation": "x", "status": "accepted" }""")).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SendAsync(HttpMethod.Post, path, advertiser.Token, "{}")).Status);

        // Two taps at once make one appeal.
        var both = await Task.WhenAll(SendAsync(HttpMethod.Post, path, advertiser.Token, Explanation), SendAsync(HttpMethod.Post, path, advertiser.Token, Explanation));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], both.Select(r => r.Status).Order());
        var after = (await SendAsync(HttpMethod.Get, path, advertiser.Token)).Body;
        Assert.Equal(("open", false), (after.GetProperty("status").GetString(), after.GetProperty("canAppeal").GetBoolean()));

        var id = await OpenAppealAsync(second, listingId);
        Assert.Equal("same_decider", (await SendAsync(HttpMethod.Get, $"/admin/v1/appeals/{id}", first)).Body.GetProperty("blocked").GetString());
        var detail = (await SendAsync(HttpMethod.Get, $"/admin/v1/appeals/{id}", second)).Body;
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("blocked").ValueKind);
        Assert.Contains("Please look again.", detail.GetProperty("explanation").GetString(), StringComparison.Ordinal);
        Assert.True((await SendAsync(HttpMethod.Get, "/admin/v1/dashboard", second)).Body.GetProperty("openAppeals").GetInt32() >= 1);

        var support = TestTokens.Admin(Guid.CreateVersion7(), ["support"]);
        Assert.Equal("permission", (await SendAsync(HttpMethod.Get, $"/admin/v1/appeals/{id}", support)).Body.GetProperty("blocked").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", support, "{}")).Status);
        var refused = await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", first, "{}");
        Assert.Equal((HttpStatusCode.Forbidden, "appeal.same_decider"), (refused.Status, refused.Body.GetProperty("code").GetString()));

        var accepted = await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", second, """{ "note": "Lease seen." }""");
        Assert.True(accepted.Status == HttpStatusCode.OK, accepted.Raw);
        Assert.Equal("accepted", accepted.Body.GetProperty("appeal").GetProperty("status").GetString());
        Assert.Equal("appeal.closed", (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/decline", second, "{}")).Body.GetProperty("code").GetString());

        // Hidden until the advertiser shows it again; the removal stays in its history.
        var mine = await SendAsync(HttpMethod.Get, $"/listings/v1/my-listings/{listingId}", advertiser.Token);
        Assert.Contains("\"paused\"", mine.Raw, StringComparison.Ordinal);
        Assert.Equal("removed,restored", await db.ScalarAsync<string>("admin", $"SELECT string_agg(action, ',' ORDER BY seq) FROM listing.listing_history WHERE listing_id = '{listingId}' AND action IN ('removed', 'restored')"));
        Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"/listings/v1/my-listings/{listingId}/resume", advertiser.Token)).Body.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);

        Assert.Equal($"appeal={id}; Lease seen.", await db.ScalarAsync<string>("admin", $"SELECT details FROM admin.audit_log WHERE action = 'appeal.accepted' AND target_id = '{listingId}'"));
        var notices = await DecisionsAsync(advertiser);
        Assert.Equal(["removed", "restored"], notices.Order());
        Assert.DoesNotContain("Lease seen", (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", advertiser.Token)).Raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_removed_room_request_comes_back_paused_or_stays_removed_when_the_appeal_is_declined()
    {
        var seeker = User();
        var (first, second) = (TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]), TestTokens.Admin(Guid.CreateVersion7(), ["admin"]));
        var archived = await PostRequestAsync(seeker);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/wanted/v1/my-requests/{archived}/archive", seeker.Token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/appeals/v1/wanted/{archived}", seeker.Token)).Status); // the owner closed it

        foreach (var accept in new[] { true, false })
        {
            var request = await PostRequestAsync(seeker);
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/wanted/{request}/remove", first, """{ "reason": "duplicate" }""")).Status);
            var removed = (await SendAsync(HttpMethod.Get, $"/wanted/v1/my-requests/{request}", seeker.Token)).Body;
            Assert.Equal(("archived", JsonValueKind.String), (removed.GetProperty("state").GetString(), removed.GetProperty("removedAt").ValueKind));
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/appeals/v1/wanted/{request}", seeker.Token, Explanation)).Status);

            var id = await OpenAppealAsync(second, request);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/{(accept ? "accept" : "decline")}", second, "{}")).Status);
            var now = (await SendAsync(HttpMethod.Get, $"/wanted/v1/my-requests/{request}", seeker.Token)).Body;
            Assert.Equal(accept ? "paused" : "archived", now.GetProperty("state").GetString());
            if (accept)
            {
                Assert.Equal(JsonValueKind.Null, now.GetProperty("removedAt").ValueKind);
                Assert.Equal("active", (await SendAsync(HttpMethod.Post, $"/wanted/v1/my-requests/{request}/resume", seeker.Token)).Body.GetProperty("state").GetString());
            }
            else
            {
                var state = (await SendAsync(HttpMethod.Get, $"/appeals/v1/wanted/{request}", seeker.Token)).Body;
                Assert.Equal(("declined", false), (state.GetProperty("status").GetString(), state.GetProperty("canAppeal").GetBoolean()));
            }
        }

        Assert.Equal(["appeal_declined", "removed", "removed", "restored"], (await DecisionsAsync(seeker)).Order());
    }

    [Fact]
    public async Task An_ad_whose_offer_is_live_again_comes_back_expired_and_a_deleted_one_not_at_all()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var (first, second) = (TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]), TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]));
        await RemoveAndAppealAsync(advertiser, listingId, first);
        var again = await PublishAsAsync(advertiser);
        await db.ExecuteAsync("admin", $"UPDATE listing.listing SET offer_key = (SELECT offer_key FROM listing.listing WHERE id = '{listingId}') WHERE id = '{again}'");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{await OpenAppealAsync(second, listingId)}/accept", second, "{}")).Status);
        Assert.Equal("expired", await db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{listingId}'"));

        await RemoveAndAppealAsync(advertiser, again, first);
        var id = await OpenAppealAsync(second, again);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/listings/v1/my-listings/{again}", advertiser.Token)).Status);
        var closed = await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", second, "{}");
        Assert.Equal("closed", closed.Body.GetProperty("appeal").GetProperty("status").GetString());
        Assert.Equal(1, (await DecisionsAsync(advertiser)).Count(d => d == "restored")); // nothing to tell about the deleted one
    }

    [Fact]
    public async Task A_suspended_persons_email_is_recorded_and_another_administrator_lifts_the_suspension()
    {
        var (person, _) = await PublishedListingAsync();
        _identity.Roles[person.Subject] = ["user"];
        var (first, second) = (TestTokens.Admin(Guid.CreateVersion7(), ["admin"]), TestTokens.Admin(Guid.CreateVersion7(), ["admin"]));
        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var path = $"/admin/v1/users/{person.Subject}/appeals";
        var body = JsonSerializer.Serialize(new { explanation = "My account was hacked.", receivedOn = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(_clock.Now, "Asia/Singapore").ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });

        Assert.Equal("admin.not_suspended", (await SendAsync(HttpMethod.Post, path, moderator, body)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"/admin/v1/users/{person.Subject}/suspend", first, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, path, moderator, """{ "explanation": "x", "receivedOn": "yesterday" }""")).Status);
        var recorded = await SendAsync(HttpMethod.Post, path, moderator, body);
        Assert.True(recorded.Status == HttpStatusCode.Created, recorded.Raw);
        Assert.Equal("appeal.already_made", (await SendAsync(HttpMethod.Post, path, moderator, body)).Body.GetProperty("code").GetString());
        var id = recorded.Body.GetProperty("appeal").GetProperty("id").GetGuid();
        Assert.Equal("email", recorded.Body.GetProperty("appeal").GetProperty("channel").GetString());
        Assert.Equal(id, (await SendAsync(HttpMethod.Get, $"/admin/v1/users/{person.Subject}", second)).Body.GetProperty("appeals")[0].GetProperty("id").GetGuid());

        // Moderators cannot suspend, so they cannot take a suspension back either; nor can the one who suspended.
        Assert.Equal("appeal.not_permitted", (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", moderator, "{}")).Body.GetProperty("code").GetString());
        Assert.Equal("appeal.same_decider", (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", first, "{}")).Body.GetProperty("code").GetString());
        _identity.Fail = true;
        Assert.Equal(HttpStatusCode.BadGateway, (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", second, "{}")).Status);
        _identity.Fail = false;
        Assert.Equal("accepted", (await SendAsync(HttpMethod.Post, $"/admin/v1/appeals/{id}/accept", second, "{}")).Body.GetProperty("appeal").GetProperty("status").GetString());
        Assert.Equal(0L, await CountAsync("admin.suspension", $"user_id = '{person.Subject}' AND lifted_at IS NULL"));
        Assert.Contains((person.Subject, true), _identity.Switched);
        Assert.True((await SendAsync(HttpMethod.Post, "/admin/v1/audit/verify", second)).Body.GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task Appeals_are_exported_forgotten_with_the_account_and_erased_after_their_period_only()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        await RemoveAndAppealAsync(advertiser, listingId, TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]));
        using (var zip = await ExportAsync(TestTokens.Create(advertiser.Subject)))
        {
            var appeal = Assert.Single(JsonDocument.Parse(Encoding.UTF8.GetString(Bytes(zip, "data.json"))).RootElement.GetProperty("appeals").EnumerateArray());
            Assert.Contains("Please look again.", appeal.GetProperty("explanation").GetString(), StringComparison.Ordinal);
        }

        await DeleteAccountAsync(advertiser);
        Assert.Equal(1L, await CountAsync("admin.appeal", $"user_id = '{advertiser.Subject}' AND status = 'closed' AND explanation IS NULL"));

        // The runtime role cannot delete one, nor have a recent one erased; the first decision maker cannot decide it either.
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"DELETE FROM admin.appeal WHERE user_id = '{advertiser.Subject}'"))).SqlState);
        await db.ExecuteAsync("admin", $"UPDATE admin.appeal SET closed_at = now() - interval '300 days' WHERE user_id = '{advertiser.Subject}'");
        await db.ScalarAsync<int>("shweeain_core", "SELECT admin.erase_closed_appeals('infinity')");
        Assert.Equal(1L, await CountAsync("admin.appeal", $"user_id = '{advertiser.Subject}'"));
        Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync("shweeain_core", $"UPDATE admin.appeal SET status = 'accepted', closed_by = decision_by WHERE user_id = '{advertiser.Subject}'"))).SqlState);

        await db.ExecuteAsync("admin", $"UPDATE admin.appeal SET closed_at = '2024-06-01' WHERE user_id = '{advertiser.Subject}'");
        Assert.True((await RunRetentionAsync()).Appeals >= 1);
        Assert.Equal(0L, await CountAsync("admin.appeal", $"user_id = '{advertiser.Subject}'"));
    }

    private async Task RemoveAndAppealAsync(Caller owner, Guid listingId, string moderator)
    {
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", moderator, """{ "reason": "scam" }""")).Status);
        var filed = await SendAsync(HttpMethod.Post, $"/appeals/v1/listings/{listingId}", owner.Token, Explanation);
        Assert.True(filed.Status == HttpStatusCode.Created, filed.Raw);
    }

    /// <summary>The open appeal about an ad, found through the pages of the list.</summary>
    private async Task<Guid> OpenAppealAsync(string token, Guid subjectId)
    {
        for (var path = "/admin/v1/appeals"; ;)
        {
            var page = (await SendAsync(HttpMethod.Get, path, token)).Body;
            foreach (var item in page.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("subjectId").GetGuid() == subjectId))
            {
                return item.GetProperty("id").GetGuid();
            }

            path = "/admin/v1/appeals?cursor=" + (page.GetProperty("nextCursor").GetString() ?? throw new InvalidOperationException("No such appeal."));
        }
    }

    private async Task<List<string>> DecisionsAsync(Caller person) =>
        [.. (await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", person.Token)).Body.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("kind").GetString() == "moderation_notice").Select(i => i.GetProperty("data").GetProperty("decision").GetString()!)];
}
