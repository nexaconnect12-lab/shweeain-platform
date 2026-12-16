using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using ShweEain.BuildingBlocks.Hosting;

namespace ShweEain.BuildingBlocks.Tests;

public sealed class CorrelationIdMiddlewareTests
{
    private const string Header = CorrelationIdMiddleware.HeaderName;

    // The test endpoint returns the correlation ID that downstream code sees on the request header,
    // which is what the gateway forwards.
    private static Task<WebApplication> StartAsync() => TestHostFactory.StartAsync(configureApp: app =>
        app.MapGet("/echo", (HttpContext ctx) => Results.Text($"{ctx.Request.Headers[Header]}|{CorrelationId.Get(ctx)}")));

    [Fact]
    public async Task Generates_an_id_when_the_request_has_none()
    {
        await using var app = await StartAsync();
        using var response = await app.GetTestClient().GetAsync(new Uri("/echo", UriKind.Relative));

        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.Matches("^[0-9a-f]{32}$", id);
        Assert.Equal($"{id}|{id}", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Keeps_a_valid_incoming_id_and_passes_it_downstream()
    {
        await using var app = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/echo");
        request.Headers.Add(Header, "mobile-1234.abc_DEF");

        using var response = await app.GetTestClient().SendAsync(request);

        Assert.Equal("mobile-1234.abc_DEF", Assert.Single(response.Headers.GetValues(Header)));
        Assert.Equal("mobile-1234.abc_DEF|mobile-1234.abc_DEF", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("<script>")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")] // 65 characters
    public async Task Replaces_an_invalid_incoming_id(string invalid)
    {
        await using var app = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/echo");
        request.Headers.TryAddWithoutValidation(Header, invalid);

        using var response = await app.GetTestClient().SendAsync(request);

        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.NotEqual(invalid, id);
        Assert.Matches("^[0-9a-f]{32}$", id);
    }

    [Fact]
    public async Task Error_responses_are_problem_details_carrying_the_correlation_id()
    {
        await using var app = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/does-not-exist");
        request.Headers.Add(Header, "trace-404");

        using var response = await app.GetTestClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"correlationId\":\"trace-404\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
