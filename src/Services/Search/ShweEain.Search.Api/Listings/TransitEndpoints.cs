using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.Search.Application;

namespace ShweEain.Search.Api.Listings;

/// <summary>
/// MRT picker support (MRT_SEARCH_DESIGN.md §5): <c>GET /search/v1/transit/stations?q=…&amp;country=SG</c> (autocomplete
/// over open stations) and <c>GET /search/v1/transit/lines?country=SG</c> (whole-line selection). Public, rate-limited.
/// </summary>
internal static class TransitEndpoints
{
    public static IEndpointRouteBuilder MapTransitEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/search/v1/transit");
        group.MapGet("/stations", SuggestAsync).RequireRateLimiting(SearchEndpoints.SearchPolicy);
        group.MapGet("/lines", LinesAsync).RequireRateLimiting(SearchEndpoints.SearchPolicy);
        return app;
    }

    private static async Task<Results<Ok<StationsResponse>, ProblemHttpResult>> SuggestAsync(
        TransitService transit, string? q, string? country, int? limit, CancellationToken cancellationToken)
    {
        var stations = await transit.SuggestStationsAsync(country, q, limit, cancellationToken).ConfigureAwait(false);
        return stations is null
            ? SearchEndpoints.Problem(StatusCodes.Status400BadRequest, "search.invalid_query",
                $"q is required (1–{TransitService.MaxQueryLength} characters, no control characters); limit 1–{TransitService.MaxSuggestions}; country an ISO code.")
            : TypedResults.Ok(new StationsResponse([.. stations.Select(s => new StationResponse(
                s.StationId,
                new TitleResponse(s.NameMy, s.NameEn),
                [.. s.Lines.Select(l => new StationLineResponse(l.LineCode, l.StationCode, l.Colour))],
                s.IsInterchange))]));
    }

    private static async Task<Results<Ok<LinesResponse>, ProblemHttpResult>> LinesAsync(TransitService transit, string? country, CancellationToken cancellationToken)
    {
        var lines = await transit.ListLinesAsync(country, cancellationToken).ConfigureAwait(false);
        return lines is null
            ? SearchEndpoints.Problem(StatusCodes.Status400BadRequest, "search.invalid_query", "country must be an ISO 3166-1 alpha-2 code.")
            : TypedResults.Ok(new LinesResponse([.. lines.Select(l => new LineResponse(l.Code, l.TransportType, l.Colour, new TitleResponse(l.NameMy, l.NameEn)))]));
    }
}

internal sealed record StationLineResponse(string LineCode, string StationCode, string? Colour);

internal sealed record StationResponse(int StationId, TitleResponse Name, IReadOnlyList<StationLineResponse> Lines, bool Interchange);

internal sealed record StationsResponse(IReadOnlyList<StationResponse> Items);

internal sealed record LineResponse(string Code, string TransportType, string Colour, TitleResponse Name);

internal sealed record LinesResponse(IReadOnlyList<LineResponse> Items);
