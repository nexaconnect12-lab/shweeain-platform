using System.Net;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Reports about ads that are no longer shown (K-162), through the real host.</summary>
public sealed partial class AdminApiTests
{
    private const string Scam = """{ "reason": "scam" }""";

    [Fact]
    public async Task A_paused_rented_or_deleted_listing_is_reported_only_by_people_who_had_contact()
    {
        var (advertiser, listingId) = await PublishedListingAsync();
        var writer = User();
        var caller = User();
        var stranger = User();
        await WriteAboutAsync(writer, "listing", listingId);
        await db.ExecuteAsync("admin", $"INSERT INTO messaging.contact_reveal (user_id, listing_id, advertiser_id, revealed_at) VALUES ('{caller.Subject}', '{listingId}', '{advertiser.Subject}', now())");
        var mine = $"/listings/v1/my-listings/{listingId}";
        var report = $"/reports/v1/listings/{listingId}";

        await OkAsync(HttpMethod.Post, $"{mine}/pause", advertiser.Token);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, report, writer.Token, Scam)).Status);
        var hidden = await SendAsync(HttpMethod.Post, report, stranger.Token, Scam);
        var missing = await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{Guid.CreateVersion7()}", stranger.Token, Scam);
        Assert.Equal((HttpStatusCode.NotFound, "report.subject_not_found"), (hidden.Status, hidden.Body.GetProperty("code").GetString()));

        // To a stranger a hidden ad looks like one that never existed.
        Assert.Equal(missing.Status, hidden.Status);
        foreach (var field in new[] { "code", "title" })
        {
            Assert.Equal(missing.Body.GetProperty(field).GetString(), hidden.Body.GetProperty(field).GetString());
        }

        // Marking it rented and deleting it does not help either; both reports are in one case, and staff still see the ad.
        await OkAsync(HttpMethod.Post, $"{mine}/mark-rented", advertiser.Token);
        await OkAsync(HttpMethod.Delete, mine, advertiser.Token);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, report, caller.Token, Scam)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, report, stranger.Token, Scam)).Status);
        var moderator = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var queue = await SendAsync(HttpMethod.Get, "/admin/v1/reports?kind=listing", moderator);
        var filed = queue.Body.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("subjectId").GetGuid() == listingId);
        Assert.Equal(2, filed.GetProperty("reportCount").GetInt32());
        Assert.Equal(advertiser.Subject, filed.GetProperty("reportedUserId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/admin/v1/listings/{listingId}", moderator)).Status);
    }

    [Fact]
    public async Task A_deleted_room_request_is_reported_only_by_people_who_wrote_about_it_and_staff_can_read_it()
    {
        var seeker = User();
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", seeker.Token, WantedRequest());
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        var writer = User();
        await WriteAboutAsync(writer, "wanted_request", id);

        await OkAsync(HttpMethod.Post, $"/wanted/v1/my-requests/{id}/pause", seeker.Token);
        await OkAsync(HttpMethod.Delete, $"/wanted/v1/my-requests/{id}", seeker.Token);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/reports/v1/wanted/{id}", User().Token, Scam)).Status);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/wanted/{id}", writer.Token, Scam)).Status);

        var seen = await SendAsync(HttpMethod.Get, $"/admin/v1/wanted/{id}", TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]));
        Assert.Equal(HttpStatusCode.OK, seen.Status);
        Assert.Equal(seeker.Subject, seen.Body.GetProperty("ownerId").GetGuid());
    }

    private async Task WriteAboutAsync(Caller writer, string kind, Guid subjectId)
    {
        var started = await SendAsync(HttpMethod.Post, "/messaging/v1/conversations", writer.Token, $$"""{ "subjectKind": "{{kind}}", "subjectId": "{{subjectId}}", "body": "Is it still available?" }""");
        Assert.True(started.Status == HttpStatusCode.Created, started.Raw);
    }

    private async Task OkAsync(HttpMethod method, string path, string token)
    {
        var answer = await SendAsync(method, path, token);
        Assert.True((int)answer.Status is >= 200 and < 300, $"{method} {path}: {(int)answer.Status} {answer.Raw}");
    }
}
