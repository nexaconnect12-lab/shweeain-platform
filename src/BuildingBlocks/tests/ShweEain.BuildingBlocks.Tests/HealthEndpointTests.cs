using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ShweEain.BuildingBlocks.Hosting;

namespace ShweEain.BuildingBlocks.Tests;

public sealed class HealthEndpointTests
{
    private const string SecretDetail = "Host=db.internal;Password=do-not-leak";

    private static Task<Microsoft.AspNetCore.Builder.WebApplication> StartWithReadyCheckAsync(HealthStatus status) =>
        TestHostFactory.StartAsync(configureBuilder: builder => builder.Services.AddHealthChecks()
            .AddCheck("dependency", () => new HealthCheckResult(status, SecretDetail, new InvalidOperationException(SecretDetail)),
                tags: [HealthCheckTags.Ready]));

    [Fact]
    public async Task Live_is_healthy_even_when_a_dependency_is_down()
    {
        await using var app = await StartWithReadyCheckAsync(HealthStatus.Unhealthy);
        using var response = await app.GetTestClient().GetAsync(new Uri(ServiceDefaultsExtensions.LivePath, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("checks").GetArrayLength());
    }

    [Fact]
    public async Task Ready_is_503_when_a_ready_check_fails_and_does_not_leak_details()
    {
        await using var app = await StartWithReadyCheckAsync(HealthStatus.Unhealthy);
        using var response = await app.GetTestClient().GetAsync(new Uri(ServiceDefaultsExtensions.ReadyPath, UriKind.Relative));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("status").GetString());
        var check = Assert.Single(json.RootElement.GetProperty("checks").EnumerateArray());
        Assert.Equal("dependency", check.GetProperty("name").GetString());
        Assert.Equal("Unhealthy", check.GetProperty("status").GetString());
        Assert.DoesNotContain("do-not-leak", body, StringComparison.Ordinal);
        Assert.DoesNotContain("db.internal", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ready_is_200_when_all_ready_checks_pass()
    {
        await using var app = await StartWithReadyCheckAsync(HealthStatus.Healthy);
        using var response = await app.GetTestClient().GetAsync(new Uri(ServiceDefaultsExtensions.ReadyPath, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Checks_without_the_ready_tag_do_not_affect_readiness()
    {
        await using var app = await TestHostFactory.StartAsync(configureBuilder: builder => builder.Services.AddHealthChecks()
            .AddCheck("untagged", () => HealthCheckResult.Unhealthy()));
        using var response = await app.GetTestClient().GetAsync(new Uri(ServiceDefaultsExtensions.ReadyPath, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
