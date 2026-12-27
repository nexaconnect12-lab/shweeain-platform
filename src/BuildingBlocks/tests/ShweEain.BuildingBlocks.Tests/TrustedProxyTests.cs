using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using ShweEain.BuildingBlocks.Hosting;

namespace ShweEain.BuildingBlocks.Tests;

/// <summary>Whose word counts for the client address, which rate limits go by.</summary>
public sealed class TrustedProxyTests
{
    private const string Proxy = "172.30.0.5";

    [Theory]
    [InlineData(null, Proxy, "203.0.113.7", Proxy)] // nothing configured: a header is never believed
    [InlineData("172.30.0.0/24", Proxy, "203.0.113.7", "203.0.113.7")]
    [InlineData("172.30.0.0/24", Proxy, "198.51.100.1, 203.0.113.7", "203.0.113.7")] // only what the last proxy added
    [InlineData("172.30.0.0/24", "192.0.2.9", "203.0.113.7", "192.0.2.9")] // someone who reaches the service directly
    [InlineData("172.30.0.0/24", "127.0.0.1", "203.0.113.7", "127.0.0.1")]
    public async Task Only_a_trusted_proxy_names_the_client(string? trusted, string connection, string header, string expected)
    {
        await using var app = await TestHostFactory.StartAsync(
            builder => { },
            app => app.MapGet("/ip", (HttpContext http) => http.Connection.RemoteIpAddress?.ToString()),
            trusted);
        var context = await app.GetTestServer().SendAsync(request =>
        {
            request.Request.Path = "/ip";
            request.Request.Headers["X-Forwarded-For"] = header;
            request.Connection.RemoteIpAddress = IPAddress.Parse(connection);
        });

        using var reader = new StreamReader(context.Response.Body);
        Assert.Equal(expected, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("everything")]
    [InlineData("0.0.0.0/0")]
    public void A_wrong_or_all_embracing_network_stops_the_start(string network)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection([new($"{ServiceDefaultsExtensions.TrustedNetworksKey}:0", network)]);
        Assert.Throws<InvalidOperationException>(() => builder.AddServiceDefaults("test"));
    }
}
