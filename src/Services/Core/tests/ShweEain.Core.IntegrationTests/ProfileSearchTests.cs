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
using ShweEain.BuildingBlocks.Infrastructure;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Search.Application;
using ShweEain.Testing;
using static ShweEain.Core.IntegrationTests.ListingTests;
using static ShweEain.Core.IntegrationTests.SearchReadModelTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Blocked advertisers disappear from the blocker's search results (K-40, FR-ACC-04): the Search replica of the block
/// lists, the viewer filter of Search.Api, and the whole path from <c>profile.outbox</c> through RabbitMQ.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ProfileSearchTests(DatabaseFixture db, RabbitMqFixture rabbit) : IDisposable
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private readonly SearchApiFactory _search = new(db);

    public void Dispose() => _search.Dispose();

    [Fact]
    public async Task The_block_replica_applies_only_newer_versions_and_a_deletion_is_final()
    {
        using var host = db.CreateSearchHost();
        var user = Guid.CreateVersion7();
        var (a, b) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 2, [a, b], default)));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 1, [a], default)));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 2, [], default)));
        Assert.Equal(2L, await BlockCountAsync(user));

        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 3, [b], default)));
        Assert.Equal(1L, await BlockCountAsync(user));

        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.DeleteUserAsync(user, 4, default)));
        Assert.Equal(0L, await BlockCountAsync(user));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 5, [a], default)));
        Assert.Equal(0L, await BlockCountAsync(user));

        // A deletion that overtakes every block event leaves a tombstone, so late block events are dropped.
        var late = Guid.CreateVersion7();
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.DeleteUserAsync(late, 3, default)));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ReplaceBlocksAsync(late, 1, [a], default)));
        Assert.Equal(0L, await BlockCountAsync(late));
    }

    [Fact]
    public async Task The_advertiser_replica_keeps_its_own_version_and_updates_indexed_listings()
    {
        using var host = db.CreateSearchHost();
        var early = ListingIndexProjection.Build(Snapshot("QV")) with { ContactChannels = ["in_app_chat", "phone"] };
        var user = early.AdvertiserId;
        await IndexAsync(host, early);
        Assert.Equal("unknown", await AdvertiserTypeAsync(early.ListingId));

        // Blocks and advertiser events share the user's counter but not their "last applied" version.
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ReplaceBlocksAsync(user, 3, [], default)));
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ApplyAdvertiserAsync(user, 2, "owner", [], default)));
        Assert.Equal("owner", await AdvertiserTypeAsync(early.ListingId));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ApplyAdvertiserAsync(user, 1, "agent", ["phone"], default)));
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ApplyAdvertiserAsync(user, 4, "agent", ["phone", "viber"], default)));
        Assert.Equal("agent", await AdvertiserTypeAsync(early.ListingId));
        Assert.True(await db.ScalarAsync<bool>("admin", $"SELECT contact_verified FROM search.room_listing_index WHERE listing_id = '{early.ListingId}'"));

        // Another ad of the same person that offers only the chat has no badge (K-79).
        var chatOnly = ListingIndexProjection.Build(Snapshot("QV")) with { AdvertiserId = user, ContactChannels = ["in_app_chat"] };
        await IndexAsync(host, chatOnly);
        Assert.False(await db.ScalarAsync<bool>("admin", $"SELECT contact_verified FROM search.room_listing_index WHERE listing_id = '{chatOnly.ListingId}'"));

        // A listing indexed later takes the replica's values, not the "unknown" of the listing event.
        var late = ListingIndexProjection.Build(Snapshot("QV")) with { AdvertiserId = user, ContactChannels = ["viber"] };
        await IndexAsync(host, late);
        Assert.Equal("agent", await AdvertiserTypeAsync(late.ListingId));
        Assert.Equal(2L, await CountByAsync("""{ "country": "QV", "advertiserTypes": ["agent"], "contactVerified": true }""", late.ListingId, early.ListingId, chatOnly.ListingId));

        // Hiding the phone number takes the badge from the ad that offered only that one.
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.ApplyAdvertiserAsync(user, 5, "agent", ["viber"], default)));
        Assert.Equal(1L, await CountByAsync("""{ "country": "QV", "advertiserTypes": ["agent"], "contactVerified": true }""", late.ListingId, early.ListingId, chatOnly.ListingId));

        // The deletion removes the replica and stops later advertiser events.
        Assert.Equal(IndexOutcome.Applied, await WriteAsync(host, w => w.DeleteUserAsync(user, 6, default)));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.advertiser WHERE user_id = '{user}'"));
        Assert.Equal(IndexOutcome.Stale, await WriteAsync(host, w => w.ApplyAdvertiserAsync(user, 7, "owner", [], default)));
    }

    [Fact]
    public async Task Signed_in_searches_leave_out_blocked_advertisers_and_anonymous_ones_do_not()
    {
        using var host = db.CreateSearchHost();
        var viewer = Guid.CreateVersion7();
        var blocked = ListingIndexProjection.Build(Snapshot("QB"));
        var other = ListingIndexProjection.Build(Snapshot("QB"));
        await IndexAsync(host, blocked);
        await IndexAsync(host, other);
        await WriteAsync(host, w => w.ReplaceBlocksAsync(viewer, 1, [blocked.AdvertiserId], default));

        Assert.Equal(2, (await SearchAsync(null)).Count);
        Assert.Equal([other.ListingId], await SearchAsync(TestTokens.Create(viewer)));
        Assert.Equal(2, (await SearchAsync(TestTokens.Create(Guid.CreateVersion7()))).Count);
        Assert.Equal(1L, await CountAsync(TestTokens.Create(viewer)));
        Assert.Equal(2L, await CountAsync(null));

        // A client cannot pick another user's block list through the body.
        Assert.Equal(2, (await SearchAsync(null, $$"""{ "country": "QB", "viewerId": "{{viewer}}" }""")).Count);
    }

    [Fact]
    public async Task A_token_that_fails_validation_is_refused_rather_than_ignored()
    {
        using var client = _search.CreateClient();
        foreach (var token in new[] { TestTokens.Create(Guid.CreateVersion7(), expires: DateTime.UtcNow.AddMinutes(-5)), TestTokens.Create(Guid.CreateVersion7(), signingKey: TestTokens.ForeignKey()), "garbage" })
        {
            using var request = Request("/search/v1/listings", """{ "country": "QB" }""", token);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("auth.invalid_token", json.RootElement.GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Blocks_and_the_account_deletion_reach_the_search_replica_through_RabbitMQ()
    {
        using var core = db.CreateModuleHost("shweeain_core", configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(rabbit.Settings);
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ProfileOutbox:PollIntervalMilliseconds"] = "100",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["Profile:DeletionGraceDays"] = "0",
                ["KeycloakAdmin:Enabled"] = "false",
            });
            builder.AddRabbitMq();
            builder.Services.AddTransient<IIdentityProviderAdmin, AcceptingIdentityAdmin>();
            builder.AddProfileModule();
            builder.Services.AddScoped<IListingAdvertiserLookup, ListingAdvertiserLookup>();
            builder.Services.AddScoped<IAccountClosureParticipant, ListingAccountClosure>();
            builder.AddProfileOutboxRelay();
        });
        using var search = db.CreateSearchHost(rabbit);
        await search.StartAsync();
        await core.StartAsync();
        try
        {
            var (advertiser, property) = await CreatePropertyAsync(core, "990005", Details(PropertyType.Condo), rooms: 1);
            var listingId = await DraftAsync(core, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
            await RunAsync(core, s => s.SubmitAsync(advertiser, listingId, Owner, CancellationToken.None));
            var user = Guid.CreateVersion7();

            BlockView block;
            await using (var scope = core.Services.CreateAsyncScope())
            {
                block = await scope.ServiceProvider.GetRequiredService<ProfileService>().BlockAdvertiserAsync(user, listingId, null, CancellationToken.None);
            }

            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.user_block WHERE user_id = '{user}' AND blocked_advertiser_id = '{advertiser}'") == 1, "the block in the search replica");

            await using (var scope = core.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<ProfileService>().UnblockAsync(user, block.BlockId, null, CancellationToken.None);
            }

            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.user_block_state WHERE user_id = '{user}'") == 2, "the unblock in the search replica");
            Assert.Equal(0L, await BlockCountAsync(user));

            // Block again, then delete the account: the replica ends with a tombstone and no rows.
            await using (var scope = core.Services.CreateAsyncScope())
            {
                var profiles = scope.ServiceProvider.GetRequiredService<ProfileService>();
                await profiles.BlockAdvertiserAsync(user, listingId, null, CancellationToken.None);
                await profiles.RequestDeletionAsync(user, CancellationToken.None);
                Assert.True(await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().DeleteAsync(user, CancellationToken.None));
            }

            // The advertiser's type reaches the advertiser replica the same way; a confirmed e-mail address earns no badge.
            await using (var scope = core.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<AdvertiserService>().SetupAsync(advertiser, ShweEain.Profile.Domain.AdvertiserKind.Owner, null, true, null, CancellationToken.None);
            }

            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.advertiser WHERE user_id = '{advertiser}' AND advertiser_type = 'owner' AND NOT contact_verified") == 1, "the advertiser in the search replica");

            // Showing a confirmed contact does (K-79).
            ContactView contact;
            await using (var scope = core.Services.CreateAsyncScope())
            {
                var advertisers = scope.ServiceProvider.GetRequiredService<AdvertiserService>();
                contact = await advertisers.AddContactAsync(advertiser, ShweEain.Profile.Domain.ContactKind.Phone, "91234567", false, true, CancellationToken.None);
                await db.ScalarAsync<long>("admin", $"WITH u AS (UPDATE profile.contact_channel SET verified_at = now() WHERE id = '{contact.Id}' RETURNING 1) SELECT count(*) FROM u");
            }

            await using (var scope = core.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<AdvertiserService>().UpdateContactAsync(advertiser, contact.Id, true, true, CancellationToken.None);
            }

            await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.advertiser WHERE user_id = '{advertiser}' AND contact_verified AND verified_channels = '{{phone}}'") == 1, "the confirmed contact in the search replica");

            await Eventually(async () => await db.ScalarAsync<bool>("admin", $"SELECT COALESCE((SELECT deleted FROM search.user_block_state WHERE user_id = '{user}'), false)"), "the account deletion in the search replica");
            Assert.Equal(0L, await BlockCountAsync(user));
            Assert.Equal(4L, await db.ScalarAsync<long>("admin", $"SELECT last_version FROM search.user_block_state WHERE user_id = '{user}'"));
        }
        finally
        {
            await core.StopAsync();
            await search.StopAsync();
        }
    }

    private sealed class AcceptingIdentityAdmin : IIdentityProviderAdmin
    {
        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static async Task Eventually(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Timed out waiting for {what}.");
    }

    private static async Task<IndexOutcome> WriteAsync(IHost host, Func<IUserBlockWriter, Task<IndexOutcome>> action)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IUserBlockWriter>());
    }

    private Task<string> AdvertiserTypeAsync(Guid listingId) => db.ScalarAsync<string>("admin", $"SELECT advertiser_type FROM search.room_listing_index WHERE listing_id = '{listingId}'");

    /// <summary>How many of <paramref name="ids"/> the search with <paramref name="json"/> returns.</summary>
    private async Task<long> CountByAsync(string json, params Guid[] ids) => (await SearchAsync(null, json)).Count(ids.Contains);

    private Task<long> BlockCountAsync(Guid user) => db.ScalarAsync<long>("admin", $"SELECT count(*) FROM search.user_block WHERE user_id = '{user}'");

    private static HttpRequestMessage Request(string path, string json, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private async Task<List<Guid>> SearchAsync(string? token, string json = """{ "country": "QB" }""")
    {
        using var client = _search.CreateClient();
        using var request = Request("/search/v1/listings", json, token);
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var body = JsonDocument.Parse(raw);
        return [.. body.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("listingId").GetGuid())];
    }

    private async Task<long> CountAsync(string? token)
    {
        using var client = _search.CreateClient();
        using var request = Request("/search/v1/listings/count", """{ "country": "QB" }""", token);
        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var body = JsonDocument.Parse(raw);
        return body.RootElement.GetProperty("count").GetInt64();
    }

    private sealed class SearchApiFactory(DatabaseFixture db) : WebApplicationFactory<SearchApiAssembly>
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
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
