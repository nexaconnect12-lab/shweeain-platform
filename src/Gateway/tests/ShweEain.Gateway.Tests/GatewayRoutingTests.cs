using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ShweEain.Gateway.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable",
    Justification = "xUnit disposes the fields through IAsyncLifetime.DisposeAsync.")]
public sealed class GatewayRoutingTests : IAsyncLifetime
{
    private const string CorrelationHeader = "X-Correlation-Id";
    private WebApplication? _downstream;
    private GatewayFactory? _gateway;

    public async Task InitializeAsync()
    {
        // A stand-in for Core.Api and Search.Api on a random local port. It echoes which service was hit,
        // the path it received and the correlation ID the gateway forwarded.
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _downstream = builder.Build();
        _downstream.MapGet("/search/v1/json", () => Results.Json(new { text = new string('a', 5000) }));
        _downstream.MapGet("/media/v1/photo", (HttpContext ctx) =>
        {
            ctx.Response.Headers.XContentTypeOptions = "nosniff"; // as MediaEndpoints does
            return Results.Bytes(new byte[5000], "image/jpeg");
        });
        _downstream.MapGet("/search/v1/client", (HttpContext ctx) => Results.Text(ctx.Request.Headers["X-Forwarded-For"].ToString()));
        _downstream.MapGet("/{**path}", (HttpContext ctx) =>
            Results.Text($"{ctx.Request.Path}|{ctx.Request.Headers[CorrelationHeader]}"));
        await _downstream.StartAsync();

        var address = _downstream.Services.GetRequiredService<IServer>()
            .Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        _gateway = new GatewayFactory(address);
    }

    public async Task DisposeAsync()
    {
        if (_gateway is not null)
        {
            await _gateway.DisposeAsync();
        }

        if (_downstream is not null)
        {
            await _downstream.DisposeAsync();
        }
    }

    [Theory]
    [InlineData("/search/v1/listings")]
    [InlineData("/listings/v1/listings/abc")]
    [InlineData("/location/v1/postal-codes/560123")]
    [InlineData("/profile/v1/me")]
    [InlineData("/messaging/v1/conversations")]
    [InlineData("/reports/v1/listings/abc")]
    [InlineData("/appeals/v1/listings/abc")]
    [InlineData("/feedback/v1")]
    public async Task Known_routes_are_forwarded_with_the_correlation_id(string path)
    {
        using var client = _gateway!.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(CorrelationHeader, "gw-test-1");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"{path}|gw-test-1", await response.Content.ReadAsStringAsync());
        Assert.Equal("gw-test-1", Assert.Single(response.Headers.GetValues(CorrelationHeader)));
    }

    [Fact]
    public async Task Gateway_generates_a_correlation_id_and_forwards_the_same_one()
    {
        using var client = _gateway!.CreateClient();
        using var response = await client.GetAsync(new Uri("/search/v1/listings", UriKind.Relative));

        var id = Assert.Single(response.Headers.GetValues(CorrelationHeader));
        Assert.Equal($"/search/v1/listings|{id}", await response.Content.ReadAsStringAsync());
    }

    /// <summary>The website and the reverse proxy name the visitor; the services must get that one address and nothing else (K-85).</summary>
    [Theory]
    [InlineData("172.30.55.9", "203.0.113.7", "203.0.113.7")]
    [InlineData("172.30.55.9", "198.51.100.1, 203.0.113.7", "203.0.113.7")]
    [InlineData("192.0.2.9", "203.0.113.7", "192.0.2.9")] // from outside the trusted network the header is not believed
    public async Task Services_get_the_address_a_trusted_caller_names(string connection, string header, string expected)
    {
        await using var gateway = _gateway!.WithWebHostBuilder(web => web.UseSetting("Proxy:TrustedNetworks:0", "172.30.55.0/24"));
        var context = await gateway.Server.SendAsync(request =>
        {
            request.Request.Path = "/search/v1/client";
            request.Request.Headers["X-Forwarded-For"] = header;
            request.Connection.RemoteIpAddress = IPAddress.Parse(connection);
        });

        using var reader = new StreamReader(context.Response.Body);
        Assert.Equal(expected, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("/admin/v1/users")]          // the admin API is reached only from the admin portal, never through the public gateway (ADR-0018)
    [InlineData("/admin/v1/listings/review")]
    [InlineData("/moderation/v1/listings")]  // the Phase 13 moderation API moved to /admin/v1 (Phase 20)
    [InlineData("/internal/v1/saved-items")] // Search.Api answers it to Core.Api only (K-204)
    [InlineData("/unknown")]
    [InlineData("/searchx/v1")]       // prefix must match a whole path segment
    public async Task Unknown_routes_are_404_problem_details(string path)
    {
        using var client = _gateway!.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task Json_answers_are_compressed_when_the_client_accepts_it(string encoding)
    {
        using var client = _gateway!.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/search/v1/json");
        request.Headers.Add("Accept-Encoding", encoding);
        using var response = await client.SendAsync(request);

        Assert.Equal(encoding, Assert.Single(response.Content.Headers.ContentEncoding));
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        Assert.InRange((await response.Content.ReadAsByteArrayAsync()).Length, 1, 500);
    }

    [Theory]
    [InlineData("/search/v1/json", null)]       // the client does not ask for it
    [InlineData("/media/v1/photo", "gzip")]     // a photo is compressed already
    public async Task Other_answers_stay_as_they_are(string path, string? encoding)
    {
        using var client = _gateway!.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (encoding is not null)
        {
            request.Headers.Add("Accept-Encoding", encoding);
        }

        using var response = await client.SendAsync(request);
        Assert.Empty(response.Content.Headers.ContentEncoding);
        Assert.InRange((await response.Content.ReadAsByteArrayAsync()).Length, 5000, 5100);
    }

    [Theory]
    [InlineData("/search/v1/json")]
    [InlineData("/media/v1/photo")] // the service says it too: once is enough
    [InlineData("/unknown")]
    public async Task Browsers_are_told_not_to_guess_the_kind_of_an_answer(string path)
    {
        using var client = _gateway!.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Gateway_health_is_served_locally_not_forwarded()
    {
        using var client = _gateway!.CreateClient();
        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("|", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private sealed class GatewayFactory(string downstreamAddress) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ReverseProxy:Clusters:core:Destinations:primary:Address", downstreamAddress);
            builder.UseSetting("ReverseProxy:Clusters:search:Destinations:primary:Address", downstreamAddress);
        }
    }
}
