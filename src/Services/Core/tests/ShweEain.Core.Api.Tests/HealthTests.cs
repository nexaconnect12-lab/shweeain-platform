using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ShweEain.Core.Api.Tests;

public sealed class HealthTests : IClassFixture<HealthTests.UnreachableDependenciesFactory>
{
    private readonly UnreachableDependenciesFactory _factory;

    public HealthTests(UnreachableDependenciesFactory factory) => _factory = factory;

    [Fact]
    public async Task Live_is_200_while_dependencies_are_down()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_is_503_and_reports_every_dependency_unhealthy()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var checks = json.RootElement.GetProperty("checks").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());
        Assert.Equal(["ad-rules", "postgres", "rabbitmq"], checks.Keys.Order(StringComparer.Ordinal));
        Assert.All(checks.Values, status => Assert.Equal("Unhealthy", status));
    }

    /// <summary>Points every dependency at a closed local port, so readiness must fail quickly.</summary>
    public sealed class UnreachableDependenciesFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Postgres:Host", "127.0.0.1");
            builder.UseSetting("Postgres:Port", "1");
            builder.UseSetting("Postgres:Database", "shweeain");
            builder.UseSetting("Postgres:Username", "test");
            builder.UseSetting("Postgres:Password", "test-only");
            builder.UseSetting("Postgres:ConnectTimeoutSeconds", "2");
            builder.UseSetting("RabbitMq:Host", "127.0.0.1");
            builder.UseSetting("RabbitMq:Port", "1");
            builder.UseSetting("RabbitMq:VirtualHost", "shweeain");
            builder.UseSetting("RabbitMq:Username", "test");
            builder.UseSetting("RabbitMq:Password", "test-only");
            builder.UseSetting("ListingOutbox:Enabled", "false");
            builder.UseSetting("ProfileOutbox:Enabled", "false");
            builder.UseSetting("WantedOutbox:Enabled", "false");
            builder.UseSetting("Notifications:ConsumerEnabled", "false");
            builder.UseSetting("Notifications:DispatcherEnabled", "false");
            builder.UseSetting("Profile:DeletionWorkerEnabled", "false");
            builder.UseSetting("KeycloakAdmin:Enabled", "false");
            builder.UseSetting("Auth:Authority", "https://keycloak.test/realms/shweeain");
            builder.UseSetting("Export:SearchApiBaseUrl", "https://127.0.0.1:1");
            builder.UseSetting("RabbitMq:ConnectTimeoutSeconds", "2");
        }
    }
}
