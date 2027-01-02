using System.Net;
using System.Text.Json;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The staff lists of all ads, with search (K-202), through the real host.</summary>
public sealed partial class AdminApiTests
{
    [Fact]
    public async Task Staff_find_published_listings_by_title_id_link_or_advertiser()
    {
        var (advertiser, first) = await PublishedListingAsync();
        var second = await PublishAsAsync(advertiser);
        var held = await PublishAsAsync(advertiser, HeldText);
        var token = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        const string Path = "/admin/v1/listings";

        // The advertiser's published ads; the one waiting for review is not published.
        var mine = await SendAsync(HttpMethod.Get, $"{Path}?q={advertiser.Subject}", token);
        Assert.Equal(HttpStatusCode.OK, mine.Status);
        Assert.Equal("no-store", mine.CacheControl);
        Assert.Equal(new[] { first, second }.ToHashSet(), FoundIds(mine).ToHashSet());
        var item = mine.Body.GetProperty("items")[0];
        Assert.Equal("Common room near the MRT", item.GetProperty("title").GetProperty("en").GetString());
        Assert.Equal("active", item.GetProperty("state").GetString());
        Assert.Equal(advertiser.Subject, item.GetProperty("advertiserId").GetGuid());
        Assert.Equal([held], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?state=pending_review&q={advertiser.Subject}", token)));

        // An ad's ID or a pasted link finds it in any state.
        Assert.Equal([held], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={held}", token)));
        Assert.Equal([first], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={Uri.EscapeDataString($"https://example.test/en/listings/{first}")}", token)));

        // So does its number.
        var number = await db.ScalarAsync<long>("admin", $"SELECT number FROM listing.listing WHERE id = '{held}'");
        Assert.Equal([held], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={number}", token)));

        // Words, in any case; % and _ are ordinary characters.
        Assert.Contains(first, await FoundOnAllPagesAsync($"{Path}?q=ROOM%20near", token));
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q=Common%25MRT", token)));
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q=Common_room", token)));

        // Once removed it leaves the published ads.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Path}/{first}/remove", token, """{ "reason": "duplicate" }""")).Status);
        Assert.Equal([second], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={advertiser.Subject}", token)));
        Assert.Equal([first], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?state=removed&q={advertiser.Subject}", token)));

        // And an ad its advertiser deleted is not listed at all.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/listings/v1/my-listings/{first}", advertiser.Token)).Status);
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={first}", token)));
    }

    [Fact]
    public async Task The_lists_of_ads_page_need_the_permission_and_check_their_filters()
    {
        _settings["Admin:QueuePageSize"] = "10";
        var (advertiser, first) = await PublishedListingAsync();
        List<Guid> all = [first];
        for (var i = 0; i < 10; i++)
        {
            all.Add(await PublishAsAsync(advertiser));
        }

        // Newest first: IDs start with the time. The text form sorts like the database.
        var newestFirst = all.OrderByDescending(id => id.ToString(), StringComparer.Ordinal).ToList();
        var token = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        var page = await SendAsync(HttpMethod.Get, $"/admin/v1/listings?q={advertiser.Subject}", token);
        Assert.Equal(newestFirst[..10], FoundIds(page));
        var last = await SendAsync(HttpMethod.Get, $"/admin/v1/listings?q={advertiser.Subject}&cursor={page.Body.GetProperty("nextCursor").GetString()}", token);
        Assert.Equal(newestFirst[10..], FoundIds(last));
        Assert.Equal(JsonValueKind.Null, last.Body.GetProperty("nextCursor").ValueKind);

        foreach (var path in new[] { "/admin/v1/listings", "/admin/v1/wanted" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, path, null)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, path, advertiser.Token)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, path, TestTokens.Admin(Guid.CreateVersion7(), ["support"]))).Status);
            foreach (var wrong in new[] { "state=sold", "state=draft", "cursor=x", $"q={new string('x', 201)}", "q=a%00b" })
            {
                Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, $"{path}?{wrong}", token)).Status);
            }
        }
    }

    [Fact]
    public async Task Staff_find_room_wanted_ads_by_words_id_or_poster()
    {
        var seeker = User();
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", seeker.Token, WantedRequest());
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var id = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        var token = TestTokens.Admin(Guid.CreateVersion7(), ["moderator"]);
        const string Path = "/admin/v1/wanted";

        var found = await SendAsync(HttpMethod.Get, $"{Path}?q={seeker.Subject}", token);
        Assert.Equal([id], FoundIds(found));
        Assert.Equal(seeker.Subject, found.Body.GetProperty("items")[0].GetProperty("ownerId").GetGuid());
        Assert.Contains(id, await FoundOnAllPagesAsync($"{Path}?q=quiet%20NURSE", token));
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q=quiet%25nurse", token)));
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?state=paused&q={seeker.Subject}", token)));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"{Path}/{id}/remove", token, """{ "reason": "duplicate" }""")).Status);
        Assert.Empty(FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={seeker.Subject}", token)));
        Assert.Equal([id], FoundIds(await SendAsync(HttpMethod.Get, $"{Path}?q={id}", token)));
    }

    /// <summary>Words also match the ads of other tests. The clock stands still, so the page an ad is on is chance.</summary>
    private async Task<List<Guid>> FoundOnAllPagesAsync(string path, string token)
    {
        var page = await SendAsync(HttpMethod.Get, path, token);
        var found = FoundIds(page);
        while (page.Body.GetProperty("nextCursor").GetString() is { } cursor)
        {
            page = await SendAsync(HttpMethod.Get, $"{path}&cursor={cursor}", token);
            found.AddRange(FoundIds(page));
        }

        return found;
    }

    private static List<Guid> FoundIds(Response answer)
    {
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Raw);
        return [.. answer.Body.GetProperty("items").EnumerateArray().Select(i =>
            i.TryGetProperty("listingId", out var listing) ? listing.GetGuid() : i.GetProperty("request").GetProperty("ad").GetProperty("id").GetGuid())];
    }
}
