using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ShweEain.BuildingBlocks.Tests;

/// <summary>Builds a minimal in-memory host with the ShweEain service defaults for tests.</summary>
internal static class TestHostFactory
{
    public static async Task<WebApplication> StartAsync(
        Action<WebApplicationBuilder>? configureBuilder = null,
        Action<WebApplication>? configureApp = null,
        string? trustedNetwork = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        if (trustedNetwork is not null)
        {
            builder.Configuration.AddInMemoryCollection([new($"{ShweEain.BuildingBlocks.Hosting.ServiceDefaultsExtensions.TrustedNetworksKey}:0", trustedNetwork)]);
        }

        builder.AddServiceDefaultsForTests();
        configureBuilder?.Invoke(builder);

        var app = builder.Build();
        app.UseServiceDefaultsForTests();
        configureApp?.Invoke(app);

        await app.StartAsync();
        return app;
    }

    private static void AddServiceDefaultsForTests(this WebApplicationBuilder builder) =>
        ShweEain.BuildingBlocks.Hosting.ServiceDefaultsExtensions.AddServiceDefaults(builder, "shweeain-tests");

    private static void UseServiceDefaultsForTests(this WebApplication app) =>
        ShweEain.BuildingBlocks.Hosting.ServiceDefaultsExtensions.UseServiceDefaults(app);
}
