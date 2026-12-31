using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ShweEain.Testing;

namespace ShweEain.Core.IntegrationTests;

/// <summary>The app asks which versions are current before anyone has signed in.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class AppVersionTests(DatabaseFixture db)
{
    [Theory]
    [InlineData("0", "0", 0, 0)]
    [InlineData("21", "0", 21, 0)]
    [InlineData("21", "20", 21, 20)]
    // A build that the store does not have is never demanded.
    [InlineData("21", "30", 21, 21)]
    [InlineData("0", "20", 0, 0)]
    public async Task Tells_everybody_the_newest_and_the_oldest_build(string newest, string oldest, int expectedNewest, int expectedOldest)
    {
        await using var factory = new ApiFactory(db, newest, oldest, "Android");
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/profile/v1/app-versions", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("public, max-age=300", response.Headers.CacheControl!.ToString());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var android = body.RootElement.GetProperty("android");
        Assert.Equal(expectedNewest, android.GetProperty("newestBuild").GetInt32());
        Assert.Equal(expectedOldest, android.GetProperty("oldestBuild").GetInt32());
        Assert.Equal("""{"newestBuild":0,"oldestBuild":0}""", body.RootElement.GetProperty("ios").GetRawText());
    }

    [Fact]
    public async Task The_iPhone_has_its_own_numbers()
    {
        await using var factory = new ApiFactory(db, "5", "9", "Ios");
        using var client = factory.CreateClient();
        Assert.Equal(
            """{"android":{"newestBuild":0,"oldestBuild":0},"ios":{"newestBuild":5,"oldestBuild":5}}""",
            await client.GetStringAsync(new Uri("/profile/v1/app-versions", UriKind.Relative)));
    }

    [Theory]
    [InlineData("Android")]
    [InlineData("Ios")]
    public async Task Negative_builds_stop_the_service_from_starting(string platform)
    {
        await using var factory = new ApiFactory(db, "-1", "0", platform);
        Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
    }

    private sealed class ApiFactory(DatabaseFixture db, string newest, string oldest, string platform) : WebApplicationFactory<Program>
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
                ["WantedOutbox:Enabled"] = "false",
                ["MessagingOutbox:Enabled"] = "false",
                ["Notifications:ConsumerEnabled"] = "false",
                ["Notifications:DispatcherEnabled"] = "false",
                ["AdminEvents:ConsumerEnabled"] = "false",
                ["Profile:DeletionWorkerEnabled"] = "false",
                ["KeycloakAdmin:Enabled"] = "false",
                ["Auth:Authority"] = TestTokens.Issuer,
                ["Export:SearchApiBaseUrl"] = "https://127.0.0.1:1",
                [$"AppVersions:{platform}:NewestBuild"] = newest,
                [$"AppVersions:{platform}:OldestBuild"] = oldest,
            }));
        }
    }
}
