using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Search.Application;

namespace ShweEain.Search.Api.Listings;

/// <summary>
/// Anonymous search counts for the admin portal (ADR-0024). Core.Api calls it with the administrator's own token and
/// adds its own numbers; the public gateway does not route <c>/admin</c>.
/// </summary>
internal static class StatisticsEndpoints
{
    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/admin/v1/statistics/searches", async (DateOnly from, DateOnly to, string? country, SearchStatisticsService statistics, SearchOptions options, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return await statistics.ReadAsync(country ?? options.DefaultCountryCode, from, to, ct).ConfigureAwait(false) is { } result
                ? Results.Ok(result)
                : SearchEndpoints.Problem(StatusCodes.Status400BadRequest, "statistics.invalid_period", "Choose complete days that are still kept.");
        }).RequirePermission(Permissions.StatisticsView).RequireRateLimiting(SavedEndpoints.ReadPolicy);
        return app;
    }
}
