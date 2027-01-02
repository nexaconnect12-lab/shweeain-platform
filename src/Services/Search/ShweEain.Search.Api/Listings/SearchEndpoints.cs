using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;
using ShweEain.Search.Application;

namespace ShweEain.Search.Api.Listings;

/// <summary>
/// <c>POST /search/v1/listings</c> and <c>POST /search/v1/listings/count</c> (API_DESIGN.md §7). The body is a
/// SearchFilter v1; the cursor and page size are query parameters so a saved filter stays a pure filter;
/// <c>counted=false</c> keeps a page's own search out of the statistics (ADR-0024).
/// </summary>
internal static class SearchEndpoints
{
    private const int MaxBodyBytes = 16 * 1024;

    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/search/v1/listings");
        group.MapPost("/", SearchAsync).RequireRateLimiting(SearchPolicy);
        group.MapGet("/{listingId:guid}", FindAsync).RequireRateLimiting(SearchPolicy);
        group.MapPost("/count", CountAsync).RequireRateLimiting(CountPolicy);
        return app;
    }

    public const string SearchPolicy = "search";
    public const string CountPolicy = "search-count";
    public const string SitemapPolicy = "search-sitemap";

    /// <summary>Fixed-window limits per client IP (behind the gateway, the forwarded client address; K-38).</summary>
    public static IServiceCollection AddSearchRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Limits come from the validated SearchOptions at request time, so test and environment overrides apply.
            limiter.AddPolicy(SearchPolicy, context => Window(context, context.RequestServices.GetRequiredService<SearchOptions>().SearchRequestsPerMinute));
            limiter.AddPolicy(CountPolicy, context => Window(context, context.RequestServices.GetRequiredService<SearchOptions>().CountRequestsPerMinute));
            limiter.AddPolicy(SitemapPolicy, context => Window(context, context.RequestServices.GetRequiredService<SearchOptions>().SitemapRequestsPerMinute));
        });

    private static RateLimitPartition<string> Window(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(ClientAddress.Key(context.Connection.RemoteIpAddress) ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    private static async Task<Results<Ok<SearchResponse>, ProblemHttpResult>> SearchAsync(
        HttpRequest request, ICurrentUser user, SearchService search, string? cursor, int? pageSize, bool? counted, CancellationToken cancellationToken)
    {
        var (filter, problem) = await ReadFilterAsync(request, user, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        SearchResult result;
        try
        {
            result = await search.SearchAsync(filter!, cursor, pageSize, cancellationToken, counted ?? true).ConfigureAwait(false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.QueryCanceled)
        {
            return TimedOut();
        }

        return result.Outcome switch
        {
            SearchOutcome.Ok => TypedResults.Ok(SearchResponse.From(result.Page!)),
            SearchOutcome.InvalidFilter => Invalid(result.Errors!),
            SearchOutcome.StaleCursor => Problem(StatusCodes.Status409Conflict, "search.stale_cursor", "The results changed or the cursor expired. Reload from the first page."),
            _ => Problem(StatusCodes.Status400BadRequest, "search.invalid_cursor", "The cursor is invalid or belongs to another filter."),
        };
    }

    /// <summary>One live listing as a result card, with its nearest station (the picture for shared links).</summary>
    private static async Task<Results<Ok<SearchResultItem>, ProblemHttpResult>> FindAsync(Guid listingId, IListingLookup listings, CancellationToken cancellationToken) =>
        await listings.FindAsync(listingId, cancellationToken).ConfigureAwait(false) is { } item
            ? TypedResults.Ok(SearchResultItem.From(item))
            : Problem(StatusCodes.Status404NotFound, "search.listing_not_found", "The listing is not live.");

    private static async Task<Results<Ok<CountResponse>, ProblemHttpResult>> CountAsync(HttpRequest request, ICurrentUser user, SearchService search, CancellationToken cancellationToken)
    {
        var (filter, problem) = await ReadFilterAsync(request, user, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        CountResult result;
        try
        {
            result = await search.CountAsync(filter!, cancellationToken).ConfigureAwait(false);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.QueryCanceled)
        {
            return TimedOut();
        }
        return result.Outcome == SearchOutcome.Ok ? TypedResults.Ok(new CountResponse(result.Count)) : Invalid(result.Errors!);
    }

    /// <summary>
    /// Reads the filter and attaches the signed-in caller. Search is public, but a request that sends a token which
    /// fails validation (expired, wrong audience) gets 401 instead of silently losing the caller's blocks.
    /// </summary>
    private static async Task<(SearchFilter? Filter, ProblemHttpResult? Problem)> ReadFilterAsync(HttpRequest request, ICurrentUser user, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization.Count > 0 && user.Id is null)
        {
            return (null, Problem(StatusCodes.Status401Unauthorized, "auth.invalid_token", "The access token is invalid or expired; refresh it or search without it."));
        }

        var (filter, problem) = await ReadBodyAsync(request, cancellationToken).ConfigureAwait(false);
        return (filter is null ? null : filter with { ViewerId = user.Id }, problem);
    }

    private static async Task<(SearchFilter? Filter, ProblemHttpResult? Problem)> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return (null, Problem(StatusCodes.Status415UnsupportedMediaType, "search.json_required", "Send the filter as application/json."));
        }

        if (request.ContentLength > MaxBodyBytes)
        {
            return (null, TooLarge());
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return (null, TooLarge());
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            var filter = JsonSerializer.Deserialize<SearchFilter>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), SearchJson.Options);
            return filter is null
                ? (null, Invalid(new Dictionary<string, string[]> { ["$"] = ["A filter object is required."] }))
                : (filter, null);
        }
        catch (JsonException ex)
        {
            // The path may hold attacker-chosen property names: cap it rather than echo it whole.
            var path = string.IsNullOrEmpty(ex.Path) ? "$" : ex.Path.Length <= 80 ? ex.Path : ex.Path[..80] + "…";
            return (null, Invalid(new Dictionary<string, string[]> { [path] = ["Unknown field, wrong type or malformed JSON."] }));
        }
    }

    private static ProblemHttpResult TimedOut() => Problem(StatusCodes.Status503ServiceUnavailable, "search.timeout", "The search took too long. Narrow the filter and try again.");

    private static ProblemHttpResult TooLarge() => Problem(StatusCodes.Status413PayloadTooLarge, "search.filter_too_large", "The filter is too large.");

    private static ProblemHttpResult Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The search filter is invalid.", extensions: new Dictionary<string, object?>
        {
            ["code"] = "search.invalid_filter",
            ["errors"] = errors,
        });

    internal static ProblemHttpResult Problem(int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}

internal sealed record MoneyResponse(string Amount, string Currency)
{
    public static MoneyResponse Of(decimal amount, string currency) => new(amount.ToString("F2", CultureInfo.InvariantCulture), currency);

    public static MoneyResponse? OfNullable(decimal? amount, string currency) => amount is { } value ? Of(value, currency) : null;
}

internal sealed record PriceResponse(string Amount, string Currency, string Basis, string Period);

internal sealed record DepositResponse(string Status, MoneyResponse? Amount, bool AmountDerived);

internal sealed record FeeResponse(string Status, MoneyResponse? Amount);

internal sealed record CostEstimateResponse(MoneyResponse? Monthly, MoneyResponse? MoveIn, bool Complete);

internal sealed record OccupancyResponse(int? Max, int? Current, int? AvailableSpaces);

internal sealed record HouseRulesResponse(string OwnerStaying, string Cooking, string Smoking, string Visitors, string Pets, string ForGender);

internal sealed record LeaseResponse(DateOnly AvailableFrom, int? MinMonths, int? MaxMonths, bool TermsStated);

internal sealed record TitleResponse(string? My, string? En);

internal sealed record SearchResultItem(
    Guid ListingId,
    TitleResponse Title,
    string PropertyType,
    string FlatType,
    string Arrangement,
    IReadOnlyList<string> RoomTypes,
    IReadOnlyList<string> BathroomTypes,
    IReadOnlyList<string> Furnishing,
    IReadOnlyList<string> BedTypes,
    PriceResponse Price,
    DepositResponse Deposit,
    FeeResponse AgentFee,
    string Utilities,
    CostEstimateResponse CostEstimate,
    OccupancyResponse Occupancy,
    HouseRulesResponse HouseRules,
    LeaseResponse Lease,
    IReadOnlyList<int> AmenityIds,
    string AdvertiserType,
    bool ContactVerified,
    int PhotoCount,
    Guid? CoverPhotoId,
    IReadOnlyList<Guid> PhotoIds,
    DateTimeOffset ListedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? AvailabilityConfirmedAt,
    string? Score,
    NearestStationResponse? NearestStation,
    int? DistanceFromPointM,
    MapPointResponse? ApproximateLocation)
{
    public static SearchResultItem From(SearchItem i) => new(
        i.ListingId,
        new TitleResponse(i.TitleMy, i.TitleEn),
        i.PropertyType,
        i.FlatType,
        i.Arrangement,
        i.RoomTypes,
        i.BathroomTypes,
        i.Furnishings,
        i.BedTypes,
        new PriceResponse(i.PriceAmount.ToString("F2", CultureInfo.InvariantCulture), i.Currency, i.PriceBasis, i.PricePeriod),
        new DepositResponse(i.DepositStatus, MoneyResponse.OfNullable(i.DepositAmount, i.Currency), i.DepositAmountDerived),
        new FeeResponse(i.AgentFeeStatus, MoneyResponse.OfNullable(i.AgentFeeAmount, i.Currency)),
        i.UtilitiesStatus,
        new CostEstimateResponse(MoneyResponse.OfNullable(i.EstMonthlyTotal, i.Currency), MoneyResponse.OfNullable(i.EstMoveInTotal, i.Currency), i.CostEstimateComplete),
        new OccupancyResponse(i.MaxOccupancy, i.CurrentOccupants, i.AvailableSpaces),
        new HouseRulesResponse(i.OwnerStaying, i.CookingPolicy, i.SmokingPolicy, i.VisitorPolicy, i.PetPolicy, i.ForGender),
        new LeaseResponse(i.AvailableFrom, i.MinLeaseMonths, i.MaxLeaseMonths, i.MinLeaseMonths is not null || i.MaxLeaseMonths is not null),
        i.AmenityIds,
        i.AdvertiserType,
        i.ContactVerified,
        i.PhotoCount,
        i.CoverPhotoId,
        i.PhotoIds ?? [],
        i.ListedAt,
        i.UpdatedAt,
        i.AvailabilityConfirmedAt,
        i.Score?.ToString("F4", CultureInfo.InvariantCulture),
        i.NearestStation is { } s ? new NearestStationResponse(s.StationId, new TitleResponse(s.NameMy, s.NameEn), s.Codes, s.LineColours, s.DistanceM, true, MapPointResponse.Of(s.Location)) : null,
        i.DistanceFromPointM,
        MapPointResponse.Of(i.ApproximateLocation));
}

/// <summary>MRT_SEARCH_DESIGN.md §4. <c>straightLine</c> is always true: the UI labels it "approx. straight-line distance" (FR-SRCH-03).</summary>
internal sealed record NearestStationResponse(int StationId, TitleResponse Name, IReadOnlyList<string> Codes, IReadOnlyList<string?> LineColours, int? DistanceM, bool StraightLine, MapPointResponse? Location);

/// <summary>Five decimals, about a metre: of a listing the centre of its public grid cell, never the building (T-23, T-31).</summary>
internal sealed record MapPointResponse(double Lat, double Lng)
{
    public static MapPointResponse? Of(MapPoint? p) => p is null ? null : new(Math.Round(p.Latitude, 5), Math.Round(p.Longitude, 5));
}

/// <summary><c>suggestions</c> is always present and empty in Phase 07 (relaxation suggestions, FR-SRCH-15, come later).</summary>
internal sealed record SearchResponse(IReadOnlyList<SearchResultItem> Items, string? NextCursor, string Sort, DateTimeOffset AsOf, IReadOnlyList<object> Suggestions)
{
    public static SearchResponse From(SearchPage page) => new([.. page.Items.Select(SearchResultItem.From)], page.NextCursor, page.Sort, page.AsOf, []);
}

internal sealed record CountResponse(long Count);

/// <summary>Marker for <c>WebApplicationFactory</c> in tests that also reference Core.Api (both have a <c>Program</c>).</summary>
public sealed class SearchApiAssembly
{
}
