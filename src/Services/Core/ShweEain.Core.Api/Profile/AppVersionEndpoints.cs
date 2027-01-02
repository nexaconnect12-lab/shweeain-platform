using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace ShweEain.Core.Api.Profile;

/// <summary>
/// The app versions in Google Play and in the App Store, which count their builds apart, by build number. 0 means "say nothing": a server that was never told about versions
/// never asks anyone to update.
/// </summary>
internal sealed class AppVersionOptions
{
    public const string SectionName = "AppVersions";

    public Platform Android { get; set; } = new();

    public Platform Ios { get; set; } = new();

    [Range(0, 86_400)] public int CacheSeconds { get; set; } = 300;

    internal sealed class Platform
    {
        /// <summary>The newest build everybody can install. Older apps show a notice that can be put away.</summary>
        [Range(0, int.MaxValue)] public int NewestBuild { get; set; }

        /// <summary>The oldest build that may still be used. Older apps show only a page that asks for the update.</summary>
        [Range(0, int.MaxValue)] public int OldestBuild { get; set; }
    }
}

/// <summary><c>GET /profile/v1/app-versions</c>: which app versions are current. Anonymous; the app sends nothing about itself.</summary>
internal static class AppVersionEndpoints
{
    public static WebApplicationBuilder AddAppVersions(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<AppVersionOptions>().Bind(builder.Configuration.GetSection(AppVersionOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.Android is { NewestBuild: >= 0, OldestBuild: >= 0 }, "AppVersions:Android builds cannot be negative.")
            .Validate(o => o.Ios is { NewestBuild: >= 0, OldestBuild: >= 0 }, "AppVersions:Ios builds cannot be negative.")
            .ValidateOnStart();
        return builder;
    }

    public static IEndpointRouteBuilder MapAppVersionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/profile/v1/app-versions", (IOptions<AppVersionOptions> options, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = $"public, max-age={options.Value.CacheSeconds}";
            return TypedResults.Ok(new AppVersionsResponse(AppVersionResponse.From(options.Value.Android), AppVersionResponse.From(options.Value.Ios)));
        }).WithTags("Profile").WithName("GetAppVersions").AllowAnonymous();
        return app;
    }
}

internal sealed record AppVersionsResponse(AppVersionResponse Android, AppVersionResponse Ios);

internal sealed record AppVersionResponse(int NewestBuild, int OldestBuild)
{
    /// <summary>Never demands a build that the store does not have: that would lock everybody out.</summary>
    public static AppVersionResponse From(AppVersionOptions.Platform platform) =>
        new(platform.NewestBuild, Math.Min(platform.OldestBuild, platform.NewestBuild));
}
