using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShweEain.Location.Application;
using ShweEain.Location.Infrastructure;
using ShweEain.Location.Infrastructure.Persistence;
using Npgsql;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// Postal codes looked up at OneMap (a stand-in here: the tests never call the real service), connected as
/// <c>shweeain_core</c>, and the committed Singapore dataset. The addresses are invented.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class AddressLookupTests(DatabaseFixture db)
{
    [Fact]
    public async Task An_address_is_asked_for_once_and_stored_with_its_town_and_an_event()
    {
        await db.ExecuteAsync("admin", "UPDATE location.area SET boundary = 'SRID=4326;MULTIPOLYGON(((103.50 1.50,103.52 1.50,103.52 1.52,103.50 1.52,103.50 1.50)))' WHERE key = 'SYN-WESTGATE'");
        using var oneMap = new FakeOneMap(Result("880001", "10A", "SAINT GEORGE'S AVENUE 3", "NIL", "1.51", "103.51"));
        using var host = Host(oneMap);

        var first = await LookupAsync(host, "880001");
        var second = await LookupAsync(host, "880001");

        Assert.Equal(PostalLookupOutcome.Found, first.Outcome);
        Assert.Equal(("10A", "Saint George's Avenue 3", null), (first.Address!.Block, first.Address.Street, first.Address.Building));
        Assert.Equal((1.51, 103.51), (first.Address.Location.Latitude, first.Address.Location.Longitude));
        Assert.Equal(first.Address.Street, second.Address!.Street);
        Assert.Equal((1, 1), (oneMap.SignIns, oneMap.Searches));
        Assert.Equal("test-token-1", oneMap.LastAuthorization);
        Assert.Equal("SYN-WESTGATE", await db.ScalarAsync<string>("admin",
            "SELECT a.key FROM location.postal_lookup p JOIN location.area a ON a.id = p.area_id WHERE p.postal_code = '880001'"));

        var payload = await db.ScalarAsync<string>("admin", "SELECT payload::text FROM location.outbox WHERE aggregate_key = 'postal:SG:880001'");
        Assert.Contains("\"areaId\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("George", payload, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_town_edge_belongs_to_the_nearest_town_and_an_address_far_from_any_has_none()
    {
        await db.ExecuteAsync("admin", "UPDATE location.area SET boundary = 'SRID=4326;MULTIPOLYGON(((103.50 1.50,103.52 1.50,103.52 1.52,103.50 1.52,103.50 1.50)))' WHERE key = 'SYN-WESTGATE'");
        using var oneMap = new FakeOneMap(
            Result("880002", "1", "EDGE ROAD", "EDGE POINT", "1.51", "103.5205"), // about 55 m outside
            Result("880003", "2", "FAR ROAD", "NIL", "1.51", "103.6"));
        using var host = Host(oneMap);

        Assert.Equal("Edge Point", (await LookupAsync(host, "880002")).Address!.Building);
        Assert.Equal(PostalLookupOutcome.Found, (await LookupAsync(host, "880003")).Outcome);
        Assert.Equal("880002:SYN-WESTGATE,880003:none", await db.ScalarAsync<string>("admin", """
            SELECT string_agg(p.postal_code || ':' || COALESCE(a.key, 'none'), ',' ORDER BY p.postal_code)
            FROM location.postal_lookup p LEFT JOIN location.area a ON a.id = p.area_id WHERE p.postal_code IN ('880002', '880003')
            """));
    }

    [Fact]
    public async Task Members_asking_at_the_same_time_all_get_the_address()
    {
        using var oneMap = new FakeOneMap(Result("880004", "4", "BUSY ROAD", "NIL", "1.6", "103.6"));
        using var host = Host(oneMap);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => LookupAsync(host, "880004")));

        Assert.All(results, r => Assert.Equal("Busy Road", r.Address?.Street));
        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM location.outbox WHERE aggregate_key = 'postal:SG:880004'"));
        Assert.Equal(1, oneMap.SignIns);
    }

    [Fact]
    public async Task A_place_that_only_mentions_the_number_is_not_the_address()
    {
        using var oneMap = new FakeOneMap(Result("880999", "5", "OTHER ROAD", "880005 TOWER", "1.6", "103.6")) { ReturnEverything = true };
        using var host = Host(oneMap);

        Assert.Equal(PostalLookupOutcome.NotFound, (await LookupAsync(host, "880005")).Outcome);
    }

    [Theory]
    [InlineData("880012", "GREEN COURT", "GREEN COURT", "Green Court")]
    [InlineData("880013", "BREAD SHOP", "GREEN PLAZA", null)]
    [InlineData("880014", "BREAD SHOP", "NIL", null)]
    public async Task A_shop_in_the_building_does_not_become_its_name(string postalCode, string first, string second, string? expected)
    {
        using var oneMap = new FakeOneMap(
            Result(postalCode, "12", "SHOP ROAD", first, "1.6", "103.6"), Result(postalCode, "12", "SHOP ROAD", second, "1.6", "103.6"));
        using var host = Host(oneMap);

        var address = (await LookupAsync(host, postalCode)).Address!;

        Assert.Equal(("12", "Shop Road", expected), (address.Block, address.Street, address.Building));
    }

    [Fact]
    public async Task A_refused_token_is_renewed_once()
    {
        using var oneMap = new FakeOneMap(Result("880006", "6", "TOKEN ROAD", "NIL", "1.6", "103.6"), Result("880007", "7", "TOKEN ROAD", "NIL", "1.6", "103.6"));
        var clock = new MovableClock(DatabaseFixture.Now);
        using var host = Host(oneMap, clock);
        await LookupAsync(host, "880006");

        oneMap.RefusedToken = "test-token-1";
        clock.Now += TimeSpan.FromMinutes(5);
        var result = await LookupAsync(host, "880007");

        Assert.Equal(PostalLookupOutcome.Found, result.Outcome);
        Assert.Equal((2, "test-token-2"), (oneMap.SignIns, oneMap.LastAuthorization));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.OK, "<html>maintenance</html>")]
    [InlineData(HttpStatusCode.OK, "{\"error\":\"quota\"}")]
    public async Task A_failing_service_is_reported_as_unavailable_never_as_an_unknown_code(HttpStatusCode status, string body)
    {
        using var oneMap = new FakeOneMap { SearchAnswer = () => new HttpResponseMessage(status) { Content = new StringContent(body) } };
        using var host = Host(oneMap);

        Assert.Equal(PostalLookupOutcome.Unavailable, (await LookupAsync(host, "880008")).Outcome);
    }

    [Fact]
    public async Task A_wrong_password_is_not_tried_again_at_once()
    {
        using var oneMap = new FakeOneMap { RefuseSignIn = true };
        var clock = new MovableClock(DatabaseFixture.Now);
        using var host = Host(oneMap, clock);

        Assert.Equal(PostalLookupOutcome.Unavailable, (await LookupAsync(host, "880009")).Outcome);
        Assert.Equal(PostalLookupOutcome.Unavailable, (await LookupAsync(host, "880009")).Outcome);
        Assert.Equal((1, 0), (oneMap.SignIns, oneMap.Searches));

        clock.Now += TimeSpan.FromMinutes(2);
        await LookupAsync(host, "880009");
        Assert.Equal(2, oneMap.SignIns);
    }

    [Fact]
    public async Task The_log_gives_the_reason_of_a_refused_sign_in_but_never_the_account()
    {
        using var oneMap = new FakeOneMap { RefuseSignIn = true };
        using var log = new CollectingLog();
        using var host = Host(oneMap, log: log);

        await LookupAsync(host, "880011");

        var line = Assert.Single(log.Lines, l => l.Contains("refused the sign-in", StringComparison.Ordinal));
        Assert.Contains("User *** is not confirmed (***)", line, StringComparison.Ordinal);
        Assert.DoesNotContain(log.Lines, l => l.Contains("880011", StringComparison.Ordinal) || l.Contains("owner@example.invalid", StringComparison.Ordinal) || l.Contains("not-a-real-one", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_daily_limit_holds_for_all_together_and_stored_codes_keep_working_until_the_next_day()
    {
        // The day after the other tests, so their lookups do not count here; the stand-in's token still works then.
        var day = DateOnly.FromDateTime(DatabaseFixture.Now.UtcDateTime).AddDays(1);
        var clock = new MovableClock(new DateTimeOffset(day, new TimeOnly(15, 59), TimeSpan.Zero)); // 23:59 in Singapore
        using var oneMap = new FakeOneMap(
            Result("880021", "1", "LIMIT ROAD", "NIL", "1.6", "103.6"), Result("880022", "2", "LIMIT ROAD", "NIL", "1.6", "103.6"),
            Result("880023", "3", "LIMIT ROAD", "NIL", "1.6", "103.6"), Result("880024", "4", "LIMIT ROAD", "NIL", "1.6", "103.6"));
        using var log = new CollectingLog();
        using var first = Host(oneMap, clock, log: log, searchesPerDay: 3);
        using var second = Host(oneMap, clock, searchesPerDay: 3); // another instance shares the count

        var results = await Task.WhenAll(LookupAsync(first, "880021"), LookupAsync(second, "880022"), LookupAsync(first, "880023"), LookupAsync(second, "880024"));

        Assert.Equal(3, results.Count(r => r.Outcome == PostalLookupOutcome.Found));
        Assert.Single(results, r => r.Outcome == PostalLookupOutcome.Unavailable);
        Assert.Equal(3, oneMap.Searches);
        Assert.Equal("3 of 3", await db.ScalarAsync<string>("admin", $"SELECT asked || ' of ' || day_limit FROM location.address_lookup_day WHERE day = '{day:yyyy-MM-dd}'"));

        var stored = results.First(r => r.Outcome == PostalLookupOutcome.Found).Address!.PostalCode;
        Assert.Equal(PostalLookupOutcome.Found, (await LookupAsync(first, stored)).Outcome);
        Assert.Equal(PostalLookupOutcome.Unavailable, (await LookupAsync(first, "880025")).Outcome);
        Assert.True(log.Lines.Count(l => l.Contains("limit of 3 new addresses", StringComparison.Ordinal)) <= 1);
        Assert.DoesNotContain(log.Lines, l => l.Contains("8800", StringComparison.Ordinal));

        clock.Now += TimeSpan.FromMinutes(2);
        Assert.Equal(PostalLookupOutcome.NotFound, (await LookupAsync(first, "880025")).Outcome);
        Assert.Equal(4, oneMap.Searches);
    }

    [Fact]
    public async Task People_searching_use_only_their_part_of_the_limit_and_posting_goes_on()
    {
        // A day of its own, before the others: the stand-in's token is not valid much later.
        var day = DateOnly.FromDateTime(DatabaseFixture.Now.UtcDateTime).AddDays(-2);
        var clock = new MovableClock(new DateTimeOffset(day, new TimeOnly(4, 0), TimeSpan.Zero));
        using var oneMap = new FakeOneMap(
            [.. Enumerable.Range(31, 6).Select(i => Result("8800" + i, "1", "SHARE ROAD", "NIL", "1.60123", "103.60987"))]);
        using var log = new CollectingLog();
        using var first = Host(oneMap, clock, log: log, searchesPerDay: 5); // 40% for searches: 2
        using var second = Host(oneMap, clock, searchesPerDay: 5);

        var searches = await Task.WhenAll(SearchPointAsync(first, "880031"), SearchPointAsync(second, "880032"), SearchPointAsync(first, "880033"), SearchPointAsync(second, "880034"));

        Assert.Equal(2, searches.Count(r => r.Outcome == PostalLookupOutcome.Found));
        Assert.Equal(2, searches.Count(r => r.Outcome == PostalLookupOutcome.Unavailable));
        Assert.Equal(2, oneMap.Searches);
        var found = searches.First(r => r.Point is not null).Point!;
        Assert.Equal((1.601, 103.61), (found.Latitude, found.Longitude));
        Assert.Equal(PostalLookupOutcome.Found, (await SearchPointAsync(first, found.PostalCode)).Outcome); // stored: costs nothing

        // Members posting still have the rest.
        Assert.Equal(PostalLookupOutcome.Found, (await LookupAsync(first, "880035")).Outcome);
        Assert.Equal(PostalLookupOutcome.Found, (await LookupAsync(second, "880036")).Outcome);
        Assert.Equal("4 of 5, 2", await db.ScalarAsync<string>("admin", $"SELECT asked || ' of ' || day_limit || ', ' || asked_by_searchers FROM location.address_lookup_day WHERE day = '{day:yyyy-MM-dd}'"));
        Assert.True(log.Lines.Count(l => l.Contains("used their 2 new addresses", StringComparison.Ordinal)) <= 1);
        Assert.DoesNotContain(log.Lines, l => l.Contains("8800", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_no_part_for_searches_only_stored_codes_are_found()
    {
        using var oneMap = new FakeOneMap(Result("880041", "1", "SHARE ROAD", "NIL", "1.6", "103.6"));
        using var host = Host(oneMap, searchersPercent: 0);

        Assert.Equal(PostalLookupOutcome.Unavailable, (await SearchPointAsync(host, "880041")).Outcome);
        Assert.Equal(PostalLookupOutcome.Found, (await SearchPointAsync(host, "990001")).Outcome);
        Assert.Equal(0, oneMap.Searches);
    }

    [Fact]
    public async Task Without_an_account_only_stored_codes_are_known()
    {
        using var oneMap = new FakeOneMap(Result("880010", "1", "UNSEEN ROAD", "NIL", "1.6", "103.6"));
        using var host = Host(oneMap, account: false);

        Assert.Equal(PostalLookupOutcome.NotFound, (await LookupAsync(host, "880010")).Outcome);
        Assert.Equal(PostalLookupOutcome.Found, (await LookupAsync(host, "990001")).Outcome);
        Assert.Equal(0, oneMap.SignIns);
    }

    [Fact]
    public async Task The_singapore_dataset_imports_and_every_town_boundary_is_valid()
    {
        // A database of its own: real stations would change the distances the other tests expect.
        await db.ExecuteAsync("admin", "CREATE DATABASE singapore_dataset");
        var admin = new NpgsqlConnectionStringBuilder(db.ConnectionString("admin")) { Database = "singapore_dataset" }.ConnectionString;
        await using var connection = new NpgsqlConnection(admin);
        await connection.OpenAsync();
        await using (var setup = new NpgsqlCommand("CREATE EXTENSION postgis; CREATE SCHEMA location AUTHORIZATION shweeain_owner;", connection))
        {
            await setup.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<LocationDbContext>();
        LocationModule.Configure(options, new NpgsqlConnectionStringBuilder(db.ConnectionString("shweeain_migrator", "shweeain_owner")) { Database = "singapore_dataset" }.ConnectionString);
        await using var context = new LocationDbContext(options.Options);
        await context.Database.MigrateAsync();

        var (dataset, checksum) = await LocationDatasetFile.ReadAsync(Path.Combine(DatabaseFixture.RepositoryRoot, "data", "seed", "location", "singapore-v1.json"), CancellationToken.None);
        Assert.False(dataset.Synthetic);
        var result = await new LocationDatasetImporter(context, new FixedClock(DatabaseFixture.Now)).ImportAsync(dataset, checksum, overwriteEdits: false, CancellationToken.None);
        Assert.Equal((60, 9, 187), (result.Areas.Added, result.TransitLines.Added, result.TransitStations.Added));

        await using var check = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM location.area WHERE type = 'planning_area' AND NOT (boundary IS NOT NULL AND ST_IsValid(boundary::geometry)))
                   || ',' || (SELECT count(*) FROM location.transit_station s WHERE NOT EXISTS (SELECT 1 FROM location.area a WHERE ST_DWithin(a.boundary, s.location, 100)))
                   || ',' || (SELECT string_agg(a.name_en, '/' ORDER BY s.name_en) FROM location.transit_station s JOIN location.area a ON ST_Covers(a.boundary, s.location)
                              WHERE s.name_en IN ('Ang Mo Kio', 'Clementi', 'Yishun'))
            """, connection);
        Assert.Equal("0,0,Ang Mo Kio/Clementi/Yishun", (string)(await check.ExecuteScalarAsync())!);
    }

    private static Dictionary<string, string> Result(string postal, string block, string road, string building, string latitude, string longitude) => new()
    {
        ["SEARCHVAL"] = building, ["BLK_NO"] = block, ["ROAD_NAME"] = road, ["BUILDING"] = building, ["POSTAL"] = postal,
        ["LATITUDE"] = latitude, ["LONGITUDE"] = longitude,
    };

    private IHost Host(FakeOneMap oneMap, TimeProvider? clock = null, bool account = true, CollectingLog? log = null, int searchesPerDay = 500, int searchersPercent = 40) => db.CreateModuleHost("shweeain_core", clock: clock, configure: builder =>
    {
        if (account)
        {
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Location:OneMap:BaseUrl"] = "https://onemap.invalid",
                ["Location:OneMap:Email"] = "owner@example.invalid",
                ["Location:OneMap:Password"] = "not-a-real-one",
                ["Location:OneMap:SearchesPerDay"] = searchesPerDay.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Location:OneMap:SearchersPercent"] = searchersPercent.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        }

        if (log is not null)
        {
            builder.Logging.AddProvider(log);
        }

        builder.Services.AddHttpClient<OneMapClient>().ConfigurePrimaryHttpMessageHandler(() => oneMap);
    });

    private static async Task<PostalLookupResult> LookupAsync(IHost host, string postalCode)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LocationService>().LookupPostalCodeAsync("SG", postalCode, CancellationToken.None);
    }

    private static async Task<SearchPointResult> SearchPointAsync(IHost host, string postalCode)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<LocationService>().FindSearchPointAsync("SG", postalCode, CancellationToken.None);
    }

    private sealed class CollectingLog : ILoggerProvider, ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Lines.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }

    /// <summary>Answers like the documented OneMap API: a token from an account, then a search with that token.</summary>
    private sealed class FakeOneMap(params Dictionary<string, string>[] results) : HttpMessageHandler
    {
        private int _signIns;
        private int _searches;

        public int SignIns => _signIns;

        public int Searches => _searches;

        public string? LastAuthorization { get; private set; }

        public string? RefusedToken { get; set; }

        public bool RefuseSignIn { get; init; }

        public bool ReturnEverything { get; init; }

        public Func<HttpResponseMessage>? SearchAnswer { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/auth/post/getToken", request.RequestUri!.AbsolutePath);
                var body = await request.Content!.ReadFromJsonAsync<Dictionary<string, string>>(cancellationToken);
                Assert.Equal(("owner@example.invalid", "not-a-real-one"), (body!["email"], body["password"]));
                var number = Interlocked.Increment(ref _signIns);
                return RefuseSignIn
                    ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error = "User owner@example.invalid is not confirmed (not-a-real-one)" }) }
                    : Json(new { access_token = $"test-token-{number}", expiry_timestamp = DatabaseFixture.Now.AddDays(3).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }

            Interlocked.Increment(ref _searches);
            Assert.Equal("/api/common/elastic/search", request.RequestUri!.AbsolutePath);
            LastAuthorization = request.Headers.GetValues("Authorization").Single();
            if (LastAuthorization == RefusedToken)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (SearchAnswer is not null)
            {
                return SearchAnswer();
            }

            var found = results
                .Where(r => ReturnEverything || request.RequestUri.Query.Contains("searchVal=" + r["POSTAL"], StringComparison.Ordinal)).ToList();
            return Json(new { found = found.Count, totalNumPages = 1, pageNum = 1, results = found });
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
