using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShweEain.Listing.Domain;
using ShweEain.Profile.Application;
using ShweEain.Profile.Infrastructure;
using ShweEain.Testing;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// <c>/profile/v1/me</c> through the real Core.Api host with test-signed access tokens (FR-ACC-01…06), and the account
/// deletion run against PostgreSQL with a fake identity provider.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ProfileApiTests(DatabaseFixture db) : IDisposable
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private readonly MovableClock _clock = new(DatabaseFixture.Now);
    private readonly RecordingIdentityAdmin _identity = new();
    private ApiFactory? _factory;

    private ApiFactory Factory => _factory ??= new ApiFactory(db, _clock, _identity);

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task Requests_need_a_user_access_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "", null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "", TestTokens.Create(Guid.CreateVersion7(), tokenType: "ID"))).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "", TestTokens.Create(Guid.CreateVersion7(), roles: []))).Status);
    }

    [Fact]
    public async Task The_first_read_creates_a_profile_with_defaults_and_without_account_data()
    {
        var user = Guid.CreateVersion7();
        var (status, body, raw) = await SendAsync(HttpMethod.Get, "", Token(user));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("displayName").ValueKind);
        Assert.Equal("my", body.GetProperty("language").GetString());
        Assert.Equal("system", body.GetProperty("appearance").GetString());
        Assert.True(body.GetProperty("notifications").GetProperty("messages").GetBoolean());
        Assert.False(body.GetProperty("marketingConsent").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("deletion").ValueKind);
        Assert.DoesNotContain(user.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}'"));
    }

    [Fact]
    public async Task Patch_changes_only_the_given_fields_and_refuses_unknown_or_invalid_ones()
    {
        var token = Token(Guid.CreateVersion7());
        var (status, body, _) = await SendAsync(HttpMethod.Patch, "", token, """{ "displayName": "  Ko   Aung ", "language": "en", "notifications": { "messages": false } }""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Ko Aung", body.GetProperty("displayName").GetString());
        Assert.Equal("en", body.GetProperty("language").GetString());
        Assert.False(body.GetProperty("notifications").GetProperty("messages").GetBoolean());
        Assert.True(body.GetProperty("notifications").GetProperty("savedSearchAlerts").GetBoolean());

        (_, body, _) = await SendAsync(HttpMethod.Patch, "", token, """{ "marketingConsent": true }""");
        Assert.Equal("Ko Aung", body.GetProperty("displayName").GetString());
        Assert.True(body.GetProperty("marketingConsent").GetBoolean());

        foreach (var (json, field) in new[]
        {
            ("""{ "email": "x@example.test" }""", "email"),
            ("""{ "language": "fr" }""", "language"),
            ("""{ "notifications": { "sms": true } }""", "notifications.sms"),
            ("""{ "marketingConsent": "yes" }""", "marketingConsent"),
            ("""[1]""", "body"),
            ("""not json""", "body"),
        })
        {
            (status, body, _) = await SendAsync(HttpMethod.Patch, "", token, json);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), json);
        }

        (status, body, _) = await SendAsync(HttpMethod.Patch, "", token, $$"""{ "displayName": "{{new string('x', 51)}}" }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("profile.display_name_too_long", body.GetProperty("code").GetString());

        (status, _, _) = await SendAsync(HttpMethod.Patch, "", token, $$"""{ "displayName": "{{new string('x', 20_000)}}" }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);

        // Without a Content-Length (chunked), reading still stops at the limit.
        (status, body, _) = await SendAsync(HttpMethod.Patch, "", token, $$"""{ "displayName": "{{new string('x', 20_000)}}" }""", chunked: true);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(body.GetProperty("errors").TryGetProperty("body", out _));
    }

    [Fact]
    public async Task Account_actions_are_rate_limited_per_user()
    {
        var user = Guid.CreateVersion7();
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(user))).Status);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(user))).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(Guid.CreateVersion7()))).Status);
    }

    [Fact]
    public async Task The_core_role_cannot_remove_deleted_account_records_or_rewrite_migration_history()
    {
        var denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync("shweeain_core", "DELETE FROM profile.deleted_account"));
        Assert.Equal("42501", denied.SqlState);
        denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync("shweeain_core", "UPDATE profile.deleted_account SET deleted_at = now()"));
        Assert.Equal("42501", denied.SqlState);
        denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.ExecuteAsync("shweeain_core", "DELETE FROM profile.\"__ef_migrations_history\""));
        Assert.Equal("42501", denied.SqlState);
    }

    [Fact]
    public async Task Blocks_are_made_from_a_listing_and_never_reveal_the_advertiser()
    {
        var user = Guid.CreateVersion7();
        var token = Token(user);
        var (advertiser, listingId) = await PublishedListingAsync();

        var (status, body, raw) = await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{listingId}}" }""");
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(listingId, body.GetProperty("listingId").GetGuid());
        Assert.DoesNotContain(advertiser.ToString(), raw, StringComparison.OrdinalIgnoreCase);
        var blockId = body.GetProperty("blockId").GetGuid();

        (status, body, _) = await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{listingId}}" }""");
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(blockId, body.GetProperty("blockId").GetGuid());

        (status, body, raw) = await SendAsync(HttpMethod.Get, "/blocks", token);
        Assert.Equal(blockId, Assert.Single(body.GetProperty("items").EnumerateArray()).GetProperty("blockId").GetGuid());
        Assert.DoesNotContain(advertiser.ToString(), raw, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.outbox WHERE aggregate_id = '{user}' AND event_type = 'profile.blocks_changed'"));

        // Another user cannot remove it; the owner can, once.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/blocks/{blockId}", Token(Guid.CreateVersion7()))).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/blocks/{blockId}", token)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/blocks/{blockId}", token)).Status);
        Assert.Equal(2L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.outbox WHERE aggregate_id = '{user}' AND event_type = 'profile.blocks_changed'"));

        (status, body, _) = await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{Guid.CreateVersion7()}}" }""");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("profile.listing_not_found", body.GetProperty("code").GetString());

        (status, body, _) = await SendAsync(HttpMethod.Post, "/blocks", Token(advertiser), $$"""{ "listingId": "{{listingId}}" }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("profile.block_self", body.GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/blocks", token, "{}")).Status);
        (status, body, _) = await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{listingId}}", "advertiserId": "{{advertiser}}" }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.True(body.GetProperty("errors").TryGetProperty("advertiserId", out _));

        // A listing that was never public cannot be used to find its advertiser.
        var draft = await DraftOfAsync(advertiser);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{draft}}" }""")).Status);
    }

    [Fact]
    public async Task Signing_out_everywhere_is_passed_to_the_identity_provider()
    {
        var user = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(user))).Status);
        Assert.Equal([user], _identity.SignedOut);

        // A failure must not look like success: the sessions may still be active.
        var failing = Guid.CreateVersion7();
        _identity.Failing.Add(failing);
        var (status, body, _) = await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(failing));
        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.Equal("profile.identity_provider_unavailable", body.GetProperty("code").GetString());

        // Staff are signed out on the server only (T-90): trying again would not help, so it is said differently.
        var staff = Guid.CreateVersion7();
        _identity.Staff.Add(staff);
        (status, body, _) = await SendAsync(HttpMethod.Post, "/sessions/revoke", Token(staff));
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal("profile.staff_account", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Account_deletion_hides_listings_at_once_and_removes_the_account_after_the_grace_period()
    {
        var (user, listingId) = await PublishedListingAsync();
        var draftId = await DraftOfAsync(user);
        var token = Token(user);
        var (_, other) = await PublishedListingAsync();
        await SendAsync(HttpMethod.Post, "/blocks", token, $$"""{ "listingId": "{{other}}" }""");

        var (status, body, _) = await SendAsync(HttpMethod.Post, "/deletion", token);
        Assert.Equal(HttpStatusCode.Accepted, status);
        Assert.Equal(DatabaseFixture.Now.AddDays(14), body.GetProperty("deletion").GetProperty("scheduledFor").GetDateTimeOffset());
        Assert.True(body.GetProperty("deletion").GetProperty("listingsHidden").GetBoolean());
        Assert.Equal("paused", await ListingStateAsync(listingId));

        // Cancelling keeps the account; the listing stays paused until the user resumes it.
        (status, body, _) = await SendAsync(HttpMethod.Delete, "/deletion", token);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("deletion").ValueKind);
        Assert.Equal("paused", await ListingStateAsync(listingId));
        Assert.Equal("profile.no_deletion_pending", (await SendAsync(HttpMethod.Delete, "/deletion", token)).Body.GetProperty("code").GetString());

        await SendAsync(HttpMethod.Post, "/deletion", token);
        await RunDeletionAsync();
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}'"));

        _clock.Now = DatabaseFixture.Now.AddDays(14);
        var result = await RunDeletionAsync();
        Assert.True(result.Deleted >= 1);
        Assert.Contains(user, _identity.Deleted);

        // Nobody reported the ad, so it is erased with the draft (ADR-0019; reported ads: AdminApiTests.Retention).
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM listing.listing WHERE id IN ('{listingId}', '{draftId}')"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_block WHERE user_id = '{user}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.deleted_account WHERE user_id = '{user}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.outbox WHERE aggregate_id = '{user}' AND event_type = 'profile.account_deleted'"));

        // A token issued before the deletion is still valid for a few minutes, but the account cannot come back.
        (status, body, _) = await SendAsync(HttpMethod.Get, "", token);
        Assert.Equal(HttpStatusCode.Gone, status);
        Assert.Equal("profile.account_deleted", body.GetProperty("code").GetString());
        var recent = TestTokens.Create(user, extraClaims: new Dictionary<string, object> { ["auth_time"] = _clock.Now.ToUnixTimeSeconds() });
        Assert.Equal(HttpStatusCode.Gone, (await SendAsync(HttpMethod.Post, "/deletion", recent)).Status);
    }

    [Fact]
    public async Task A_failing_identity_provider_leaves_the_account_for_the_next_run_and_blocks_cancelling()
    {
        var user = Guid.CreateVersion7();
        var token = Token(user);
        await SendAsync(HttpMethod.Post, "/deletion", token);
        _identity.Failing.Add(user);
        _clock.Now = DatabaseFixture.Now.AddDays(14);

        await RunDeletionAsync();
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}' AND deletion_started_at IS NOT NULL"));
        var (status, body, _) = await SendAsync(HttpMethod.Delete, "/deletion", token);
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal("profile.deletion_in_progress", body.GetProperty("code").GetString());

        _identity.Failing.Remove(user);
        await RunDeletionAsync();
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}' AND deletion_attempts = 1"));

        // The failed account waits DeletionCheckSeconds before the next try.
        _clock.Now = _clock.Now.AddSeconds(300);
        await RunDeletionAsync();
        Assert.Equal(0L, await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM profile.user_profile WHERE user_id = '{user}'"));
    }

    private static string Token(Guid user) => TestTokens.Create(user);

    private Task<string> ListingStateAsync(Guid id) => db.ScalarAsync<string>("admin", $"SELECT state FROM listing.listing WHERE id = '{id}'");

    private async Task<DeletionRunResult> RunDeletionAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().RunAsync(null, CancellationToken.None);
    }

    private async Task<(Guid Advertiser, Guid ListingId)> PublishedListingAsync()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Condo), rooms: 1);
        var id = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
        return (advertiser, id);
    }

    private async Task<Guid> DraftOfAsync(Guid advertiser)
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (_, property) = await CreatePropertyAsync(host, "990004", Details(PropertyType.Condo), rooms: 1, advertiser: advertiser);
        return await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
    }

    private async Task<(HttpStatusCode Status, JsonElement Body, string Raw)> SendAsync(HttpMethod method, string path, string? token, string? json = null, bool chunked = false)
    {
        using var client = Factory.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri("/profile/v1/me" + path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (json is not null)
        {
            request.Content = chunked ? new ChunkedJsonContent(json) : new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        var body = raw.Length == 0 ? default : JsonDocument.Parse(raw).RootElement.Clone();
        return (response.StatusCode, body, raw);
    }

    /// <summary>JSON content without a known length, so it is sent chunked.</summary>
    private sealed class ChunkedJsonContent : HttpContent
    {
        private readonly byte[] _bytes;

        public ChunkedJsonContent(string json)
        {
            _bytes = Encoding.UTF8.GetBytes(json);
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(_bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class RecordingIdentityAdmin : IIdentityProviderAdmin
    {
        public List<Guid> Deleted { get; } = [];

        public List<Guid> SignedOut { get; } = [];

        public HashSet<Guid> Failing { get; } = [];

        public HashSet<Guid> Staff { get; } = [];

        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken)
        {
            if (Failing.Contains(userId))
            {
                throw new IdentityProviderException("Simulated identity provider failure.");
            }

            lock (Deleted)
            {
                Deleted.Add(userId);
            }

            return Task.CompletedTask;
        }

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken)
        {
            if (Failing.Contains(userId))
            {
                throw new IdentityProviderException("Simulated identity provider failure.");
            }

            if (Staff.Contains(userId))
            {
                throw new StaffAccountProtectedException("Simulated staff account.");
            }

            SignedOut.Add(userId);
            return Task.CompletedTask;
        }
    }

    private sealed class ApiFactory(DatabaseFixture db, TimeProvider clock, IIdentityProviderAdmin identity) : WebApplicationFactory<Program>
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
                ["Profile:DeletionGraceDays"] = "14",
                ["Profile:DeletionBatchSize"] = "500",
                ["Profile:DeletionCheckSeconds"] = "300",
                ["ProfileRateLimits:SensitivePerHour"] = "6",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                services.Replace(ServiceDescriptor.Transient(_ => identity));
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
