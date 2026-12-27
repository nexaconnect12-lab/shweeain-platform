extern alias GatewayApi;
extern alias IndexerApi;
extern alias SearchApi;

using System.Collections.Concurrent;
using System.Globalization;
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
using Microsoft.Extensions.Logging;
using SearchApi::ShweEain.Search.Api.Listings;
using ShweEain.Media.Application;
using ShweEain.Profile.Application;
using ShweEain.Testing;
using SkiaSharp;
using Yarp.ReverseProxy.Forwarder;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Whole journeys across the real services (Phase 21, quality): every member request goes through the gateway to Core.Api
/// or Search.Api, and everything between them travels through the outboxes, RabbitMQ and the indexer with its alert
/// matcher. Nothing is called by hand in between. Only Keycloak and the photo store are replaced; the admin API is called
/// directly, because the gateway must not serve it.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable",
    Justification = "xUnit disposes the fields through IAsyncLifetime.DisposeAsync.")]
public sealed class JourneyTests(DatabaseFixture db, RabbitMqFixture rabbit) : IAsyncLifetime
{
    private const string Search = "/search/v1/listings";
    private const string Conversations = "/messaging/v1/conversations";
    private static readonly int[] FirstRoom = [0];
    private static readonly int[] NoStations = [];
    private static readonly string[] NoStrings = [];
    private static readonly string[] ChatOnly = ["in_app_chat"];
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly CapturedLog _log = new();
    private CoreFactory _core = null!;
    private SearchFactory _search = null!;
    private GatewayFactory _gateway = null!;
    private IndexerFactory _indexer = null!;

    public async Task InitializeAsync()
    {
        _indexer = new IndexerFactory(db, rabbit, _log);
        using (var client = _indexer.CreateClient())
        {
            // Started first and waited for, so its queue exists before Core.Api publishes.
            await Eventually(async () => (await client.GetAsync(new Uri("/health/ready", UriKind.Relative))).IsSuccessStatusCode, "the indexer");
        }

        await using (var broker = await new RabbitMQ.Client.ConnectionFactory { HostName = rabbit.Host, Port = rabbit.Port, UserName = rabbit.Username, Password = rabbit.Password }.CreateConnectionAsync())
        {
            await Eventually(async () => await QueueExistsAsync(broker, "search.indexer"), "the indexer's queue");
        }

        _core = new CoreFactory(db, rabbit, _log);
        _search = new SearchFactory(db, _log);
        _gateway = new GatewayFactory(new Forwarder(_core.Server, _search.Server), _log);
    }

    public async Task DisposeAsync()
    {
        await _gateway.DisposeAsync();
        await _search.DisposeAsync();
        await _core.DisposeAsync();
        await _indexer.DisposeAsync();
    }

    [Fact]
    public async Task An_ad_goes_from_posting_through_review_search_alert_and_chat_to_a_report_and_its_removal()
    {
        var (advertiser, tenant) = (User(), User());
        var moderator = TestTokens.Admin(Guid.CreateVersion7());

        // The tenant saves a search before the ad exists.
        var station = await StationNear990002Async(advertiser);
        await Eventually(async () => (await SendAsync(HttpMethod.Post, Search, null, Filter(station))).Status == HttpStatusCode.OK, "the station in the search service");
        var saved = await SendAsync(HttpMethod.Post, "/search/v1/saved-searches", tenant.Token, $$"""{ "name": "Near work", "filter": {{Filter(station)}}, "frequency": "instant" }""");
        Assert.True(saved.Status == HttpStatusCode.Created, saved.Raw);

        // The advertiser posts with a photo. The first ad waits for a moderator and is nowhere to be seen.
        await BecomeAdvertiserAsync(advertiser);
        var photo = await UploadAsync(advertiser);
        var listingId = await PublishAsync(advertiser, "#21-101", 1_357, "pending_review", photo);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, "/admin/v1/listings/review", moderator)).Status); // not through the gateway

        // Approved: in search with its photo, on the public page, and the tenant is alerted.
        Assert.Equal(HttpStatusCode.NoContent, (await AdminAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/approve", moderator)).Status);
        await Eventually(async () => await FindAsync(listingId, station) is not null, "the approved ad in search");
        var card = (await FindAsync(listingId, station))!.Value;
        Assert.Equal(photo, card.GetProperty("coverPhotoId").GetGuid());
        Assert.Equal(photo, Assert.Single(card.GetProperty("photoIds").EnumerateArray()).GetGuid());
        Assert.DoesNotContain("21-101", card.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        var image = await SendAsync(HttpMethod.Get, $"/media/v1/photos/{photo}/thumb", null);
        Assert.Equal(HttpStatusCode.OK, image.Status);
        var alert = await NotificationAsync(tenant, "saved_search_match", listingId);
        Assert.Equal("Near work", alert.GetProperty("data").GetProperty("savedSearchName").GetString());

        // The tenant saves the room and writes; the advertiser is told (a push only, never in the inbox), answers, and the tenant reads it.
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Put, $"/search/v1/saved-listings/{listingId}", tenant.Token)).Status);
        await AcceptTermsAsync(tenant);
        var started = await SendAsync(HttpMethod.Post, Conversations, tenant.Token, JsonSerializer.Serialize(new { subjectKind = "listing", subjectId = listingId, body = "Is the room still available?" }));
        Assert.True(started.Status == HttpStatusCode.Created, started.Raw);
        var conversation = started.Body.GetProperty("conversation").GetProperty("id").GetGuid();
        await Eventually(async () => await db.ScalarAsync<long>("admin", $"SELECT count(*) FROM notification.notification WHERE user_id = '{advertiser.Subject}' AND data::text LIKE '%{conversation}%'") == 1, "the advertiser's message notification");
        Assert.Equal(1L, (await SendAsync(HttpMethod.Get, "/messaging/v1/unread-count", advertiser.Token)).Body.GetProperty("count").GetInt64());
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, $"{Conversations}/{conversation}/messages", advertiser.Token, """{ "body": "Yes. Please pay a deposit first." }""")).Status);
        var history = await SendAsync(HttpMethod.Get, $"{Conversations}/{conversation}/messages", tenant.Token);
        Assert.Equal("Yes. Please pay a deposit first.", history.Body.GetProperty("items")[0].GetProperty("body").GetString());

        // The tenant reports the conversation and the ad; both reach the moderators.
        Assert.True((int)(await SendAsync(HttpMethod.Post, $"{Conversations}/{conversation}/report", tenant.Token, """{ "reason": "scam" }""")).Status is >= 200 and < 300);
        Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{listingId}", tenant.Token, """{ "reason": "scam" }""")).Status);
        Assert.NotNull(await CaseAsync(moderator, "listing", listingId));
        await Eventually(async () => await CaseAsync(moderator, "conversation", conversation) is not null, "the conversation report in the queue");

        // Removed: gone from search and the public page, still in the tenant's saved rooms as unavailable, and explained.
        Assert.Equal(HttpStatusCode.NoContent, (await AdminAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/remove", moderator, """{ "reason": "scam" }""")).Status);
        Assert.Equal(HttpStatusCode.Gone, (await SendAsync(HttpMethod.Get, $"/listings/v1/listings/{listingId}", null)).Status);
        await Eventually(async () => await FindAsync(listingId, station) is null, "the removed ad to leave search");
        var room = Assert.Single((await SendAsync(HttpMethod.Get, "/search/v1/saved-listings", tenant.Token)).Body.GetProperty("items").EnumerateArray());
        Assert.False(room.GetProperty("available").GetBoolean());
        var notice = await NotificationAsync(advertiser, "moderation_notice", listingId);
        Assert.Equal("scam", notice.GetProperty("data").GetProperty("reason").GetString());

        // The four services logged their work, but no password, token, unit number or message text (K-20).
        Assert.NotEmpty(_log.Lines);
        string[] secrets = [db.PasswordOf("shweeain_core"), db.PasswordOf("shweeain_search"), db.PasswordOf("shweeain_search_api"), rabbit.Password, advertiser.Token, tenant.Token, moderator, "21-101", "still available", "pay a deposit"];
        Assert.DoesNotContain(_log.Lines, line => secrets.Any(secret => line.Contains(secret, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_room_request_reaches_an_advertiser_with_a_fitting_ad_and_a_suspension_hides_the_ad_until_its_owner_returns()
    {
        var (seeker, advertiser) = (User(), User());
        _core.Identity.Roles[advertiser.Subject] = ["user"];
        await BecomeAdvertiserAsync(advertiser);
        var listingId = await PublishAsync(advertiser, "#21-102", 742, "pending_review");
        Assert.Equal(HttpStatusCode.NoContent, (await AdminAsync(HttpMethod.Post, $"/admin/v1/listings/{listingId}/approve", TestTokens.Admin(Guid.CreateVersion7()))).Status);
        await Eventually(async () => await FindAsync(listingId) is not null, "the ad in search");

        // A fitting request: the advertiser is told and finds it among the matches of the ad.
        await AcceptTermsAsync(seeker);
        var posted = await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", seeker.Token, JsonSerializer.Serialize(new
        {
            kind = "room_wanted",
            criteria = new { stationIds = NoStations, lineCodes = NoStrings, budget = new { max = 743, basis = "per_room" }, roomTypes = NoStrings, groupSize = 1, moveIn = "2027-02-01", flexibleDays = 7 },
            lifestyle = new { aboutMe = NoStrings, lookingFor = NoStrings },
            description = new { en = "Nurse looking for a quiet room." },
            contactChannels = ChatOnly,
        }));
        Assert.True(posted.Status == HttpStatusCode.Created, posted.Raw);
        var requestId = posted.Body.GetProperty("ad").GetProperty("id").GetGuid();
        await NotificationAsync(advertiser, "wanted_match", requestId);
        var matches = await SendAsync(HttpMethod.Get, $"{Search}/{listingId}/wanted-matches", advertiser.Token);
        Assert.Contains(requestId, matches.Body.GetProperty("requestIds").EnumerateArray().Select(e => e.GetGuid()));

        var admin = TestTokens.Admin(Guid.CreateVersion7(), ["admin"]);
        Assert.Equal(HttpStatusCode.Created, (await AdminAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/suspend", admin, """{ "reason": "fake_listings" }""")).Status);
        await Eventually(async () => await FindAsync(listingId) is null, "the suspended advertiser's ad to leave search");
        var refused = await SendAsync(HttpMethod.Post, $"/listings/v1/my-listings/{listingId}/resume", advertiser.Token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.Status);
        Assert.Contains("listing.advertiser_suspended", refused.Raw, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.OK, (await AdminAsync(HttpMethod.Post, $"/admin/v1/users/{advertiser.Subject}/unsuspend", admin, "{}")).Status);
        var resumed = await SendAsync(HttpMethod.Post, $"/listings/v1/my-listings/{listingId}/resume", advertiser.Token);
        Assert.True((int)resumed.Status is >= 200 and < 300, resumed.Raw);
        await Eventually(async () => await FindAsync(listingId) is not null, "the resumed ad back in search");
    }

    /// <summary>A passive declare of a missing queue closes its channel, so each check uses a throwaway channel.</summary>
    private static async Task<bool> QueueExistsAsync(RabbitMQ.Client.IConnection broker, string queue)
    {
        await using var channel = await broker.CreateChannelAsync();
        try
        {
            await channel.QueueDeclarePassiveAsync(queue, CancellationToken.None);
            return true;
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            return false;
        }
    }

    private static Caller User()
    {
        var subject = Guid.CreateVersion7();
        return new Caller(subject, TestTokens.Create(subject));
    }

    private static string Filter(int? station = null) => station is { } id
        ? string.Create(CultureInfo.InvariantCulture, $$"""{ "country": "SG", "location": { "stations": [{{id}}], "maxDistanceM": 2000 }, "price": { "basis": "per_room", "max": "1400" } }""")
        : """{ "country": "SG", "price": { "basis": "per_room", "max": "743" } }""";

    private async Task<int> StationNear990002Async(Caller caller) =>
        (await SendAsync(HttpMethod.Get, "/location/v1/postal-codes/990002", caller.Token)).Body.GetProperty("nearbyStations")[0].GetProperty("stationId").GetInt32();

    private async Task AcceptTermsAsync(Caller caller)
    {
        var version = (await SendAsync(HttpMethod.Get, "/profile/v1/me/terms", caller.Token)).Body.GetProperty("requiredVersion").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/terms", caller.Token, $$"""{ "version": {{version}} }""")).Status);
    }

    private async Task BecomeAdvertiserAsync(Caller caller)
    {
        await AcceptTermsAsync(caller);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/profile/v1/me/advertiser", caller.Token, """{ "advertiserType": "owner" }""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, "/profile/v1/me/advertiser/declarations", caller.Token, """{ "version": 1 }""")).Status);
    }

    private async Task<Guid> PublishAsync(Caller advertiser, string unit, int price, string expectedState, params Guid[] photos)
    {
        var data = JsonSerializer.Serialize(new
        {
            countryCode = "SG",
            postalCode = "990002",
            unitNumber = unit,
            property = new { propertyType = "hdb", flatType = "four_room", ownerStaying = "yes" },
            rooms = new object[] { new { roomType = "common", bathroomType = "shared", maxOccupancy = 2 } },
            offer = new
            {
                arrangement = "whole_room",
                roomIndexes = FirstRoom,
                priceAmount = price,
                priceBasis = "per_room",
                deposit = new { status = "required", months = 1 },
                agentFee = new { status = "none" },
                utilities = new { status = "included" },
                maxOccupancy = 2,
                availableFrom = "2027-01-15",
                minLeaseMonths = 6,
            },
            text = new { titleEn = "Common room near the MRT", descriptionEn = "Bright common room, shared bathroom." },
            contactChannels = ChatOnly,
            photoIds = photos,
        });
        var draft = await SendAsync(HttpMethod.Post, "/listings/v1/drafts", advertiser.Token, $$"""{ "data": {{data}} }""");
        Assert.True(draft.Status == HttpStatusCode.Created, draft.Raw);
        var published = await SendAsync(HttpMethod.Post, $"/listings/v1/drafts/{draft.Body.GetProperty("id").GetGuid()}/publish", advertiser.Token, """{ "version": 1 }""");
        Assert.True(published.Status == HttpStatusCode.Created, published.Raw);
        Assert.Equal(expectedState, published.Body.GetProperty("state").GetString());
        return published.Body.GetProperty("listingId").GetGuid();
    }

    private async Task<Guid> UploadAsync(Caller caller)
    {
        using var surface = SKSurface.Create(new SKImageInfo(1200, 900));
        surface.Canvas.Clear(new SKColor(21, 101, 192));
        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        using var content = new ByteArrayContent(jpeg.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        var uploaded = await SendAsync(_gateway.CreateClient(), HttpMethod.Post, "/media/v1/photos", caller.Token, content);
        Assert.True(uploaded.Status == HttpStatusCode.Created, uploaded.Raw);
        return uploaded.Body.GetProperty("id").GetGuid();
    }

    /// <summary>The ad's search card, or null when no page of the results has it.</summary>
    private async Task<JsonElement?> FindAsync(Guid listingId, int? station = null)
    {
        string? cursor = null;
        do
        {
            var page = await SendAsync(HttpMethod.Post, $"{Search}?pageSize=50{(cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor))}", null, Filter(station));
            Assert.True(page.Status == HttpStatusCode.OK, page.Raw);
            foreach (var item in page.Body.GetProperty("items").EnumerateArray())
            {
                if (item.GetProperty("listingId").GetGuid() == listingId)
                {
                    return item;
                }
            }

            cursor = page.Body.GetProperty("nextCursor").GetString();
        }
        while (cursor is not null);
        return null;
    }

    /// <summary>Waits for a notification of the kind that names <paramref name="about"/> in its data.</summary>
    private async Task<JsonElement> NotificationAsync(Caller caller, string kind, Guid about)
    {
        JsonElement? found = null;
        await Eventually(async () =>
        {
            var inbox = await SendAsync(HttpMethod.Get, "/notifications/v1/inbox", caller.Token);
            foreach (var item in inbox.Body.GetProperty("items").EnumerateArray())
            {
                if (item.GetProperty("kind").GetString() == kind && item.GetProperty("data").GetRawText().Contains(about.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    found = item;
                }
            }

            return found is not null;
        }, $"the {kind} notification");
        return found!.Value;
    }

    private async Task<Guid?> CaseAsync(string moderator, string kind, Guid subjectId)
    {
        var queue = await AdminAsync(HttpMethod.Get, $"/admin/v1/reports?kind={kind}", moderator);
        Assert.True(queue.Status == HttpStatusCode.OK, queue.Raw);
        return queue.Body.GetProperty("items").EnumerateArray().Where(c => c.GetProperty("subjectId").GetGuid() == subjectId).Select(c => (Guid?)c.GetProperty("id").GetGuid()).SingleOrDefault();
    }

    private async Task Eventually(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!await condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                Assert.Fail($"Timed out waiting for {what}. Warnings of the services:\n" + string.Join("\n", _log.Lines.Where(l => l[0] is 'W' or 'E' or 'C').TakeLast(20)));
            }

            await Task.Delay(200);
        }
    }

    private Task<Response> SendAsync(HttpMethod method, string path, string? token, string? json = null) => SendAsync(_gateway.CreateClient(), method, path, token, Json(json));

    private Task<Response> AdminAsync(HttpMethod method, string path, string token, string? json = null) => SendAsync(_core.CreateClient(), method, path, token, Json(json));

    private static StringContent? Json(string? json) => json is null ? null : new StringContent(json, Encoding.UTF8, "application/json");

    private static async Task<Response> SendAsync(HttpClient client, HttpMethod method, string path, string? token, HttpContent? content)
    {
        using var owned = client;
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        return new Response(response.StatusCode, raw.StartsWith('{') ? JsonDocument.Parse(raw).RootElement.Clone() : default, raw);
    }

    private sealed record Caller(Guid Subject, string Token);

    private sealed record Response(HttpStatusCode Status, JsonElement Body, string Raw);

    private static Dictionary<string, string?> Common(DatabaseFixture db, string role) => new()
    {
        ["Postgres:Host"] = db.Host,
        ["Postgres:Port"] = db.Port.ToString(CultureInfo.InvariantCulture),
        ["Postgres:Database"] = "shweeain",
        ["Postgres:Username"] = role,
        ["Postgres:Password"] = db.PasswordOf(role),
        ["Auth:Authority"] = TestTokens.Issuer,
    };

    /// <summary>Core.Api with its outbox relays and consumers running, as in production.</summary>
    private sealed class CoreFactory(DatabaseFixture db, RabbitMqFixture rabbit, ILoggerProvider log) : WebApplicationFactory<Program>
    {
        public FakeIdentity Identity { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.AddProvider(log));
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(Common(db, "shweeain_core")).AddInMemoryCollection(rabbit.Settings).AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Time-driven jobs stay off: they would act on the rows of the other tests in the shared database.
                ["Notifications:DispatcherEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["Listing:MaintenanceEnabled"] = "false",
                ["Wanted:MaintenanceEnabled"] = "false",
                ["Media:CleanupEnabled"] = "false",
                ["Retention:Enabled"] = "false",
                // Waiting by polling is not what these limits are for.
                ["Notifications:ReadsPerMinute"] = "1000",
                ["Admin:RequestsPerMinute"] = "1000",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                services.Replace(ServiceDescriptor.Singleton<IIdentityAccountSwitch>(Identity));
                services.Replace(ServiceDescriptor.Singleton<IIdentityProviderAdmin>(Identity));
                services.Replace(ServiceDescriptor.Singleton<IMediaStorage>(new MemoryStorage()));
                TestTokens.UseTestKeys(services);
            });
        }
    }

    private sealed class SearchFactory(DatabaseFixture db, ILoggerProvider log) : WebApplicationFactory<SearchApiAssembly>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.AddProvider(log));
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(Common(db, "shweeain_search_api")).AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Redis:Host"] = "127.0.0.1",
                ["Redis:Port"] = "1",
                ["Redis:Password"] = "unused",
                ["Search:SearchRequestsPerMinute"] = "1000",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                TestTokens.UseTestKeys(services);
            });
        }
    }

    /// <summary>Search.Indexer with its consumer, alert matcher and alert outbox running, as in production.</summary>
    private sealed class IndexerFactory(DatabaseFixture db, RabbitMqFixture rabbit, ILoggerProvider log) : WebApplicationFactory<IndexerApi::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.AddProvider(log));
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(Common(db, "shweeain_search")).AddInMemoryCollection(rabbit.Settings).AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Alerts:PollIntervalMilliseconds"] = "250",
            }));
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now)));
        }
    }

    /// <summary>The real gateway with its real routes; only the sockets to the two services are in memory.</summary>
    private sealed class GatewayFactory(IForwarderHttpClientFactory forwarder, ILoggerProvider log) : WebApplicationFactory<GatewayApi::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.AddProvider(log));
            builder.UseSetting("ReverseProxy:Clusters:core:Destinations:primary:Address", "http://core.test");
            builder.UseSetting("ReverseProxy:Clusters:search:Destinations:primary:Address", "http://search.test");
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(forwarder)));
        }
    }

    private sealed class Forwarder(TestServer core, TestServer search) : IForwarderHttpClientFactory
    {
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
            new(context.ClusterId == "search" ? search.CreateHandler() : core.CreateHandler());
    }

    private sealed class FakeIdentity : IIdentityAccountSwitch, IIdentityProviderAdmin
    {
        public ConcurrentDictionary<Guid, string[]> Roles { get; } = new();

        public Task<string?> EmailAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken) => Task.FromResult<Guid?>(null);

        public Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>?>(Roles.GetValueOrDefault(userId));

        public Task SetEnabledAsync(Guid userId, bool enabled, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignOutEverywhereAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteUserAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class CapturedLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }

    private sealed class MemoryStorage : IMediaStorage
    {
        private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

        public Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
        {
            _objects[key] = content;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(_objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public Task DeleteAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
        {
            foreach (var key in keys)
            {
                _objects.TryRemove(key, out _);
            }

            return Task.CompletedTask;
        }
    }
}
