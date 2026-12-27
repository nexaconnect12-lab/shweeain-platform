extern alias SearchApi;

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SearchApi::ShweEain.Search.Api.Listings;
using ShweEain.Core.Api.Admin;
using ShweEain.Search.Application;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The statistics page (ADR-0024): real searches through Search.Api, read by Core.Api with the administrator's token.</summary>
public sealed partial class AdminApiTests
{
    private const string StatisticsPath = "/admin/v1/statistics";

    [Fact]
    public async Task Only_admins_see_statistics_and_the_page_works_without_the_search_service()
    {
        foreach (var role in new[] { "moderator", "support" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, StatisticsPath, TestTokens.Admin(Guid.CreateVersion7(), [role]))).Status);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, StatisticsPath + "?period=2020-01", Admin)).Status);

        // Nothing listens at the configured search address.
        var alone = await SendAsync(HttpMethod.Get, StatisticsPath + "?period=7d", Admin);
        Assert.True(alone.Status == HttpStatusCode.OK, alone.Raw);
        Assert.Equal("no-store", alone.CacheControl);
        Assert.Equal(JsonValueKind.Null, alone.Body.GetProperty("searches").ValueKind);
        Assert.Equal(7, alone.Body.GetProperty("days").GetArrayLength());
    }

    [Fact]
    public async Task Searches_are_counted_without_the_person_and_shown_with_ads_and_reports()
    {
        // A day of its own: other tests search, publish and report on the usual one.
        _clock.Now = DatabaseFixture.Now.AddDays(40);
        var day = DateOnly.FromDateTime(_clock.Now.ToOffset(TimeSpan.FromHours(8)).DateTime);
        const int Busy = 985_001;
        const int Quiet = 985_002;
        using (var indexer = db.CreateSearchHost())
        await using (var scope = indexer.Services.CreateAsyncScope())
        {
            var writer = scope.ServiceProvider.GetRequiredService<ILocationIndexWriter>();
            foreach (var (id, name, code) in new[] { (Busy, "Zinnia Statistics", "ZS1"), (Quiet, "Yarrow Statistics", "ZS2") })
            {
                await writer.UpsertStationAsync("SG", new TransitStationContract(id, "SYN-STN-" + code, new NameContract(name, null), new GeoContract(1.21, 103.61 + (id - Busy) / 100.0), new DateOnly(2000, 1, 1), null,
                    [new StationLineContract("ZSL", code, id - Busy + 1)]), 1, default);
            }
        }

        using var search = new StatisticsSearchFactory(db, _clock);
        using (var client = search.CreateClient())
        {
            async Task SearchAsync(string filter, string query = "")
            {
                using var response = await client.PostAsync(new Uri("/search/v1/listings" + query, UriKind.Relative), new StringContent(filter, Encoding.UTF8, "application/json"));
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            for (var i = 0; i < 12; i++)
            {
                await SearchAsync($$"""{ "location": { "stations": [{{Busy}}] }, "keywords": "secret words" }""");
            }

            for (var i = 0; i < 9; i++)
            {
                await SearchAsync($$"""{ "location": { "stations": [{{Quiet}}] } }""");
                await SearchAsync($$"""{ "location": { "stations": [{{Quiet}}] } }""", "?counted=false");
                await SearchAsync("{}");
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(new Uri($"/admin/v1/statistics/searches?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}", UriKind.Relative))).StatusCode);
        }

        var (advertiser, rented) = await PublishedListingAsync();
        await PublishAsAsync(advertiser);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Post, $"/listings/v1/my-listings/{rented}/mark-rented", advertiser.Token)).Status);
        var tenant = User();
        var other = await PublishAsAsync(advertiser);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/wanted/v1/my-requests", tenant.Token, WantedRequest())).Status);
        var reported = await SendAsync(HttpMethod.Post, $"/reports/v1/listings/{other}", tenant.Token, """{ "reason": "scam" }""");
        Assert.True((int)reported.Status is 200 or 201 or 202 or 204, reported.Raw);

        // Written by the background job; the rows hold a day, a kind, a place and a number.
        var where = $"WHERE day = '{day:yyyy-MM-dd}' AND country_code = 'SG'";
        for (var i = 0; i < 100 && await db.ScalarAsync<long>("admin", $"SELECT COALESCE(sum(searches), 0)::bigint FROM search.search_daily_stat {where} AND kind = 'total'") < 21; i++)
        {
            await Task.Delay(100);
        }

        Assert.Equal($"no_result::21,station:{Busy}:12,station:{Quiet}:9,total::21",
            await db.ScalarAsync<string>("admin", $"SELECT string_agg(kind || ':' || place || ':' || searches, ',' ORDER BY kind, place) FROM search.search_daily_stat {where}"));

        // The next day they can be read.
        _clock.Now = _clock.Now.AddDays(1);
        using var core = Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddHttpClient<ISearchStatisticsReader, SearchApiStatisticsReader>().ConfigurePrimaryHttpMessageHandler(() => search.Server.CreateHandler())));
        using var portal = core.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new("Bearer", Admin);
        using var answer = JsonDocument.Parse(await portal.GetStringAsync(new Uri(StatisticsPath + "?period=7d", UriKind.Relative)));
        var root = answer.RootElement;
        var searches = root.GetProperty("searches");
        Assert.Equal((21, 21, 10), (searches.GetProperty("total").GetInt32(), searches.GetProperty("noResult").GetInt32(), searches.GetProperty("hideBelow").GetInt32()));
        Assert.Equal(await db.ScalarAsync<string>("admin", "SELECT min(day)::text FROM search.search_daily_stat WHERE country_code = 'SG' AND kind = 'total'"), searches.GetProperty("countedFrom").GetString());
        var place = searches.GetProperty("places").EnumerateArray().Single(); // the quiet station is below 10
        Assert.Equal(("station", "Zinnia Statistics", 12), (place.GetProperty("kind").GetString(), place.GetProperty("nameEn").GetString(), place.GetProperty("searches").GetInt32()));

        var days = root.GetProperty("days").EnumerateArray().ToList();
        var last = days[^1];
        Assert.Equal($"{day:yyyy-MM-dd}", last.GetProperty("day").GetString());
        Assert.Equal((21, 3, 1, 1, 1), (last.GetProperty("searches").GetInt32(), last.GetProperty("newListings").GetInt32(), last.GetProperty("newWanted").GetInt32(), last.GetProperty("rented").GetInt32(), last.GetProperty("reports").GetInt32()));
        Assert.Equal(JsonValueKind.Null, days[0].GetProperty("searches").ValueKind);
        var reason = root.GetProperty("reportReasons").EnumerateArray().Single();
        Assert.Equal(("scam", 1), (reason.GetProperty("reason").GetString(), reason.GetProperty("count").GetInt32()));
    }

    [Fact]
    public async Task Search_counts_are_kept_by_search_api_alone_and_deleted_after_13_months()
    {
        const string Row = "INSERT INTO search.search_daily_stat VALUES ('2025-01-31', 'XS', 'total', '', 5), (DATE '2025-01-31' + 500, 'XS', 'total', '', 5)";
        foreach (var role in new[] { "shweeain_search", "shweeain_core" })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(role, Row))).SqlState);
        }

        await db.ExecuteAsync("shweeain_search_api", Row);
        using (var search = new StatisticsSearchFactory(db, _clock))
        {
            using var client = search.CreateClient();
            for (var i = 0; i < 100 && await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.search_daily_stat WHERE country_code = 'XS'") > 1; i++)
            {
                await Task.Delay(100);
            }
        }

        Assert.Equal(1L, await db.ScalarAsync<long>("admin", "SELECT count(*) FROM search.search_daily_stat WHERE country_code = 'XS'"));
    }

    private sealed class StatisticsSearchFactory(DatabaseFixture db, TimeProvider clock) : WebApplicationFactory<SearchApiAssembly>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Postgres:Host"] = db.Host,
                ["Postgres:Port"] = db.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Postgres:Database"] = "shweeain",
                ["Postgres:Username"] = "shweeain_search_api",
                ["Postgres:Password"] = db.PasswordOf("shweeain_search_api"),
                ["Redis:Host"] = "127.0.0.1",
                ["Redis:Port"] = "1",
                ["Redis:Password"] = "unused",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["SearchStatistics:FlushSeconds"] = "1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(clock);
                TestTokens.UseTestKeys(services);
            });
        }
    }
}
