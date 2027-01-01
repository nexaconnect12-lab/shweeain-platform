using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShweEain.Listing.Domain;
using static ShweEain.Core.IntegrationTests.ListingTests;

namespace ShweEain.Core.IntegrationTests;

/// <summary><c>GET /listings/v1/listings/{id}</c> through the real Core.Api host, connected as <c>shweeain_core</c>.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class ListingApiTests(DatabaseFixture db) : IDisposable
{
    private static readonly AdvertiserStanding Owner = new(AdvertiserType.Owner, false, false, true);
    private readonly ApiFactory _factory = new(db);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Active_listing_is_public_without_advertiser_or_moderation_data()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990001", Details(PropertyType.Condo, otherOccupants: null), rooms: 1);
        var id = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], maxLease: null));
        await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));

        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri($"/listings/v1/listings/{id}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.Equal(id, root.GetProperty("id").GetGuid());
        Assert.Equal("per_room", root.GetProperty("price").GetProperty("basis").GetString());
        Assert.Equal("Synthetic Central Avenue", root.GetProperty("address").GetProperty("street").GetString());
        // K-70: no block, postal code or map point in the public response.
        Assert.Equal(["street", "building", "town"], root.GetProperty("address").EnumerateObject().Select(p => p.Name));
        Assert.False(root.TryGetProperty("location", out _));
        Assert.DoesNotContain("990001", body, StringComparison.Ordinal);
        Assert.DoesNotContain("postalCode", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("latitude", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"block\"", body, StringComparison.OrdinalIgnoreCase);
        // K-33/K-42: no coordinates at all, so certainly not the exact building point the Listing module keeps.
        foreach (var key in new[] { "longitude", "\"lat\"", "\"lng\"", "coordinates", "\"point\"" })
        {
            Assert.DoesNotContain(key, body, StringComparison.OrdinalIgnoreCase);
        }

        var exactLatitude = await db.ScalarAsync<double>("admin", $"SELECT ST_Y(public_point::geometry) FROM listing.property WHERE id = '{property.PropertyId}'");
        var exactLongitude = await db.ScalarAsync<double>("admin", $"SELECT ST_X(public_point::geometry) FROM listing.property WHERE id = '{property.PropertyId}'");
        Assert.DoesNotContain(exactLatitude.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture), body, StringComparison.Ordinal);
        Assert.DoesNotContain(exactLongitude.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture), body, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("lease").GetProperty("maxMonths").ValueKind);
        Assert.Equal(["in_app_chat"], root.GetProperty("contactChannels").EnumerateArray().Select(c => c.GetString()));
        // Phase 12: only the public advertiser summary (type, declared CEA number, badge); null without a profile. Never an ID.
        Assert.Equal(JsonValueKind.Null, root.GetProperty("advertiser").ValueKind);
        Assert.DoesNotContain("advertiserId", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("review", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(property.PropertyId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(property.RoomIds[0].ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(advertiser.ToString(), body, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(PropertyType.Landed)]
    [InlineData(PropertyType.Shophouse)]
    [InlineData(PropertyType.Other)]
    [InlineData(PropertyType.Hdb)]
    [InlineData(PropertyType.Apartment)]
    public async Task A_home_that_may_be_one_households_own_shows_only_its_town_to_the_public_and_everything_to_staff(PropertyType type)
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var details = Details(type, otherOccupants: null) with { OwnerStaying = YesNoUnknown.Yes, FlatType = type == PropertyType.Hdb ? FlatType.FourRoom : FlatType.NotApplicable };
        var (advertiser, property) = await CreatePropertyAsync(host, "990001", details, rooms: 1);
        var id = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0], maxLease: null));
        await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));

        using var client = _factory.CreateClient();
        var body = await client.GetStringAsync(new Uri($"/listings/v1/listings/{id}", UriKind.Relative));
        using var json = JsonDocument.Parse(body);
        var address = json.RootElement.GetProperty("address");
        if (type is PropertyType.Hdb or PropertyType.Apartment)
        {
            Assert.Equal("Synthetic Central Avenue", address.GetProperty("street").GetString());
            Assert.Equal("Synthetic Plaza", address.GetProperty("building").GetString());
            Assert.Equal(JsonValueKind.Null, address.GetProperty("town").ValueKind);
        }
        else
        {
            Assert.DoesNotContain("Synthetic Central Avenue", body, StringComparison.Ordinal);
            Assert.DoesNotContain("Synthetic Plaza", body, StringComparison.Ordinal);
            Assert.False(string.IsNullOrEmpty(address.GetProperty("town").GetProperty("en").GetString()));
        }

        // Moderators check the real address.
        using var scope = host.Services.CreateScope();
        var staff = await scope.ServiceProvider.GetRequiredService<ShweEain.Listing.Application.ListingModerationService>().GetAsync(id, CancellationToken.None);
        Assert.Equal("Synthetic Central Avenue", staff!.Listing.Street);
        Assert.Equal("Synthetic Plaza", staff.Listing.Building);
    }

    [Fact]
    public async Task Opening_many_ads_is_limited_per_address_and_per_member()
    {
        using var limited = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ListingRateLimits:DetailsPerMinute"] = "100",
            ["ListingRateLimits:DetailsPerDay"] = "2",
        })));
        using var client = limited.CreateClient();
        async Task<HttpStatusCode> OpenAsync()
        {
            using var response = await client.GetAsync(new Uri($"/listings/v1/listings/{Guid.CreateVersion7()}", UriKind.Relative));
            return response.StatusCode;
        }

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], [await OpenAsync(), await OpenAsync(), await OpenAsync()]);
        using var other = await client.GetAsync(new Uri("/listings/v1/amenities", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);

        // A signed-in member has an allowance of their own, also behind the same address.
        client.DefaultRequestHeaders.Authorization = new("Bearer", ShweEain.Testing.TestTokens.Create(Guid.CreateVersion7()));
        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], [await OpenAsync(), await OpenAsync(), await OpenAsync()]);
    }

    [Fact]
    public async Task Loading_very_many_photos_is_limited_and_stops_nothing_else()
    {
        using var limited = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ListingRateLimits:PhotosPerMinute"] = "2",
        })));
        using var client = limited.CreateClient();
        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++) // five, in case a new minute starts on the way
        {
            using var response = await client.GetAsync(new Uri($"/media/v1/photos/{Guid.CreateVersion7()}/thumb", UriKind.Relative));
            answers.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, answers[0]);
        Assert.Contains(HttpStatusCode.TooManyRequests, answers);
        using var other = await client.GetAsync(new Uri("/listings/v1/amenities", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Amenities_are_public_grouped_named_in_both_languages_and_cacheable()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/listings/v1/amenities", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("public, max-age=", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var groups = json.RootElement.GetProperty("groups").EnumerateArray().ToList();
        Assert.Equal(["room", "home", "building"], groups.Select(g => g.GetProperty("key").GetString()));
        Assert.All(groups, g => Assert.False(string.IsNullOrEmpty(g.GetProperty("name").GetProperty("my").GetString())));
        var aircon = groups[0].GetProperty("amenities")[0];
        Assert.Equal("Air conditioning", aircon.GetProperty("name").GetProperty("en").GetString());
        Assert.Equal("အဲကွန်း", aircon.GetProperty("name").GetProperty("my").GetString());
        Assert.True(aircon.GetProperty("id").GetInt32() > 0);
        Assert.True(aircon.GetProperty("active").GetBoolean());
    }

    [Fact]
    public async Task Drafts_and_paused_listings_are_404_and_rented_ones_are_410()
    {
        using var host = db.CreateModuleHost("shweeain_core");
        var (advertiser, property) = await CreatePropertyAsync(host, "990002", Details(PropertyType.Condo), rooms: 3);
        var draft = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[0]));
        var paused = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[1]));
        var rented = await DraftAsync(host, advertiser, property.PropertyId, Offer(property.RoomIds[2]));
        foreach (var id in new[] { paused, rented })
        {
            await RunAsync(host, s => s.SubmitAsync(advertiser, id, Owner, CancellationToken.None));
        }

        await RunAsync(host, s => s.PauseAsync(advertiser, paused, CancellationToken.None));
        await RunAsync(host, s => s.MarkRentedAsync(advertiser, rented, CancellationToken.None));

        using var client = _factory.CreateClient();
        await AssertProblemAsync(client, draft, HttpStatusCode.NotFound, "listing.not_found");
        await AssertProblemAsync(client, paused, HttpStatusCode.NotFound, "listing.not_found");
        await AssertProblemAsync(client, Guid.CreateVersion7(), HttpStatusCode.NotFound, "listing.not_found");
        await AssertProblemAsync(client, rented, HttpStatusCode.Gone, "listing.no_longer_available");
    }

    private static async Task AssertProblemAsync(HttpClient client, Guid id, HttpStatusCode status, string code)
    {
        using var response = await client.GetAsync(new Uri($"/listings/v1/listings/{id}", UriKind.Relative));
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }

    private sealed class ApiFactory(DatabaseFixture db) : WebApplicationFactory<Program>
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
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = ShweEain.Testing.TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(DatabaseFixture.Now));
                ShweEain.Testing.TestTokens.UseTestKeys(services);
            });
        }
    }
}
