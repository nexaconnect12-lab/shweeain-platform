using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// The public Location endpoints through the real Core.Api host, connected to the test database as
/// <c>shweeain_core</c>. Expected distances follow from the synthetic layout (data/seed/location).
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class LocationApiTests(DatabaseFixture db) : IDisposable
{
    private readonly CoreApiFactory _factory = new(db);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Country_is_returned_with_its_configuration()
    {
        using var json = await GetJsonAsync("/location/v1/countries/sg", HttpStatusCode.OK);
        var root = json.RootElement;

        Assert.Equal("SG", root.GetProperty("code").GetString());
        Assert.Equal("SGD", root.GetProperty("currency").GetString());
        Assert.Equal("Asia/Singapore", root.GetProperty("timeZone").GetString());
        Assert.Equal("စင်ကာပူ", root.GetProperty("name").GetProperty("my").GetString());
        Assert.Equal(["en", "my"], root.GetProperty("defaultLanguages").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Unknown_country_is_404_problem()
    {
        using var json = await GetJsonAsync("/location/v1/countries/XX", HttpStatusCode.NotFound);
        Assert.Equal("location.country_not_found", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Postal_code_returns_address_and_nearest_interchange_with_all_its_lines()
    {
        using var json = await GetJsonAsync("/location/v1/postal-codes/990001", HttpStatusCode.OK);
        var root = json.RootElement;

        Assert.Equal("Synthetic Central Avenue", root.GetProperty("street").GetString());
        var station = Assert.Single(root.GetProperty("nearbyStations").EnumerateArray());
        Assert.Equal("Central", station.GetProperty("name").GetProperty("en").GetString());
        Assert.Equal(["RD4", "GR4"], station.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("stationCode").GetString()));
        Assert.Equal("#D42E12", station.GetProperty("lines")[0].GetProperty("colour").GetString());
        Assert.Equal("straight_line", station.GetProperty("distanceKind").GetString());
        Assert.InRange(station.GetProperty("distanceM").GetInt32(), 150, 250);
    }

    [Fact]
    public async Task Stations_metres_apart_are_ordered_by_exact_not_rounded_distance()
    {
        // Cedar and Kapok are both about 1.1 km from 990002; the order follows the exact spheroid distance.
        var expected = await db.ScalarAsync<string>("admin", """
            SELECT string_agg(s.name_en, ',' ORDER BY ST_Distance(s.location, p.location), s.id)
            FROM location.transit_station s, location.postal_lookup p
            WHERE p.postal_code = '990002' AND s.key IN ('SYN-STN-CEDAR', 'SYN-STN-KAPOK')
            """);

        using var json = await GetJsonAsync("/location/v1/postal-codes/990002", HttpStatusCode.OK);
        var stations = json.RootElement.GetProperty("nearbyStations").EnumerateArray().ToList();

        Assert.Equal(expected.Split(","), stations.Select(Name));
        Assert.InRange(Math.Abs(stations[0].GetProperty("distanceM").GetInt32() - stations[1].GetProperty("distanceM").GetInt32()), 0, 5);
    }

    [Fact]
    public async Task Future_station_is_not_listed_even_when_closest()
    {
        // Laurel (opens 2030) is about 70 m from 990003; nothing else is within 2 km.
        Assert.InRange(await db.ScalarAsync<double>("admin", """
            SELECT ST_Distance(s.location, p.location) FROM location.transit_station s, location.postal_lookup p
            WHERE s.key = 'SYN-STN-LAUREL' AND p.postal_code = '990003'
            """), 0, 100);

        using var json = await GetJsonAsync("/location/v1/postal-codes/990003", HttpStatusCode.OK);
        Assert.Empty(json.RootElement.GetProperty("nearbyStations").EnumerateArray());
    }

    [Fact]
    public async Task Closed_station_is_not_listed()
    {
        // Old Quarry (closed 2025) and Fern are both about 1.1 km from 990004.
        using var json = await GetJsonAsync("/location/v1/postal-codes/990004", HttpStatusCode.OK);
        Assert.Equal(["Fern"], json.RootElement.GetProperty("nearbyStations").EnumerateArray().Select(Name));
    }

    [Fact]
    public async Task All_stations_within_the_radius_are_listed_in_order()
    {
        using var json = await GetJsonAsync("/location/v1/postal-codes/990005", HttpStatusCode.OK);
        var stations = json.RootElement.GetProperty("nearbyStations").EnumerateArray().ToList();

        Assert.Equal(["Westgate", "Maple", "Olive", "Nutmeg"], stations.Select(Name));
        var distances = stations.Select(s => s.GetProperty("distanceM").GetInt32()).ToList();
        Assert.Equal(distances.Order(), distances);
        Assert.All(distances, d => Assert.InRange(d, 0, 2000));
        Assert.Equal(["RD1", "LT1"], stations[0].GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("stationCode").GetString()));
    }

    [Fact]
    public async Task Postal_code_with_spaces_is_accepted()
    {
        using var json = await GetJsonAsync("/location/v1/postal-codes/990%20001", HttpStatusCode.OK);
        Assert.Equal("990001", json.RootElement.GetProperty("postalCode").GetString());
    }

    [Theory]
    [InlineData("/location/v1/postal-codes/12345", HttpStatusCode.BadRequest, "location.postal_code_invalid")]
    [InlineData("/location/v1/postal-codes/ABCDEF", HttpStatusCode.BadRequest, "location.postal_code_invalid")]
    [InlineData("/location/v1/postal-codes/990999", HttpStatusCode.NotFound, "location.postal_code_not_found")]
    [InlineData("/location/v1/postal-codes/990001?country=XX", HttpStatusCode.NotFound, "location.country_not_found")]
    public async Task Errors_are_problem_details_with_a_stable_code(string url, HttpStatusCode status, string code)
    {
        using var json = await GetJsonAsync(url, status);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.Equal("https://shweeain.invalid/problems/" + code.Replace('.', '-').Replace('_', '-'), json.RootElement.GetProperty("type").GetString());
        Assert.True(json.RootElement.TryGetProperty("correlationId", out _));
    }

    [Fact]
    public async Task Postal_lookup_needs_a_signed_in_member_and_is_limited_per_member()
    {
        using var client = _factory.CreateClient();
        using (var anonymous = await client.GetAsync(new Uri("/location/v1/postal-codes/990001", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        var member = ShweEain.Testing.TestTokens.Create(Guid.CreateVersion7());
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, "/location/v1/postal-codes/990001", member)).StatusCode);
        }

        // The test host allows 3 a minute: the next is refused, while another member still gets an answer.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await GetAsync(client, "/location/v1/postal-codes/990001", member)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, "/location/v1/postal-codes/990001", ShweEain.Testing.TestTokens.Create(Guid.CreateVersion7()))).StatusCode);
    }

    [Fact]
    public async Task Anyone_gets_the_approximate_point_of_a_postal_code_and_nothing_of_the_address()
    {
        using var client = _factory.CreateClient();
        using var response = await PointAsync(client, """{ "country": "SG", "postalCode": "990 001" }""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["countryCode", "postalCode", "latitude", "longitude"], json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("990001", json.RootElement.GetProperty("postalCode").GetString());
        var latitude = json.RootElement.GetProperty("latitude").GetDecimal();
        Assert.Equal(Math.Round(latitude, 3), latitude);

        foreach (var (body, status, code) in new[]
        {
            ("""{ "postalCode": "12345" }""", HttpStatusCode.BadRequest, "location.postal_code_invalid"),
            ("{}", HttpStatusCode.BadRequest, "location.postal_code_invalid"),
            ("""{ "postalCode": "990999" }""", HttpStatusCode.NotFound, "location.postal_code_not_found"),
        })
        {
            using var refused = await PointAsync(client, body);
            Assert.Equal(status, refused.StatusCode);
            Assert.Contains(code, await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // The test host allows 4 a minute.
        using var limited = await PointAsync(client, """{ "postalCode": "990001" }""");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static async Task<HttpResponseMessage> PointAsync(HttpClient client, string body)
    {
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri("/location/v1/search-points", UriKind.Relative), content);
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(url, UriKind.Relative));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private async Task<JsonDocument> GetJsonAsync(string url, HttpStatusCode expected)
    {
        using var client = _factory.CreateClient();
        // A new member per call, so the per-member limit never interferes with these checks.
        using var response = await GetAsync(client, url, ShweEain.Testing.TestTokens.Create(Guid.CreateVersion7()));
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode}: {body}");
        return JsonDocument.Parse(body);
    }

    private static string? Name(JsonElement station) => station.GetProperty("name").GetProperty("en").GetString();

    [Fact]
    public async Task An_unknown_code_is_503_while_the_address_service_does_not_answer()
    {
        using var factory = new CoreApiFactory(db, oneMap: true);
        using var client = factory.CreateClient();
        var member = ShweEain.Testing.TestTokens.Create(Guid.CreateVersion7());

        using var unknown = await GetAsync(client, "/location/v1/postal-codes/880100", member);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unknown.StatusCode);
        Assert.Contains("location.address_service_unavailable", await unknown.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var stored = await GetAsync(client, "/location/v1/postal-codes/990001", member);
        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
    }

    private sealed class CoreApiFactory(DatabaseFixture db, bool oneMap = false) : WebApplicationFactory<Program>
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
                ["ProfileOutbox:Enabled"] = "false",
                ["Profile:TermsVersion"] = "0",
                ["WantedOutbox:Enabled"] = "false",
                ["MessagingOutbox:Enabled"] = "false",
                ["Notifications:ConsumerEnabled"] = "false",
                ["AdminEvents:ConsumerEnabled"] = "false",
                ["Notifications:DispatcherEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = ShweEain.Testing.TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
                ["ListingRateLimits:PostalLookupsPerMinute"] = "3",
                ["ListingRateLimits:SearchPointsPerMinute"] = "4",
                // Nothing listens there: the tests never call the real service.
                ["Location:OneMap:BaseUrl"] = "https://127.0.0.1:1",
                ["Location:OneMap:Email"] = oneMap ? "owner@example.invalid" : null,
                ["Location:OneMap:Password"] = oneMap ? "not-a-real-one" : null,
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                ShweEain.Testing.TestTokens.UseTestKeys(services);
            });
        }
    }
}
