using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Search.Application;

namespace ShweEain.Search.Api.Listings;

/// <summary>
/// Saved rooms, saved searches (API_DESIGN.md §13, ADR-0016) and the Room Wanted requests that fit one of the caller's
/// listings. Sign-in only (<c>alerts.use</c>, <c>wanted.use</c>); answers are the caller's own data and never cached.
/// </summary>
internal static class SavedEndpoints
{
    private const int MaxBodyBytes = 16 * 1024;
    public const string ReadPolicy = "saved-read";
    public const string WritePolicy = "saved-write";
    public const string WantedMatchesPolicy = "wanted-matches";

    public static IEndpointRouteBuilder MapSavedEndpoints(this IEndpointRouteBuilder app)
    {
        var listings = app.MapGroup("/search/v1/saved-listings").RequirePermission(Permissions.AlertsUse).AddEndpointFilter(NoStore);
        listings.MapGet("/", ListListingsAsync).RequireRateLimiting(ReadPolicy);
        listings.MapGet("/ids", ListingIdsAsync).RequireRateLimiting(ReadPolicy);
        listings.MapPut("/{listingId:guid}", SaveListingAsync).RequireRateLimiting(WritePolicy);
        listings.MapDelete("/{listingId:guid}", RemoveListingAsync).RequireRateLimiting(WritePolicy);

        var searches = app.MapGroup("/search/v1/saved-searches").RequirePermission(Permissions.AlertsUse).AddEndpointFilter(NoStore);
        searches.MapGet("/", ListSearchesAsync).RequireRateLimiting(ReadPolicy);
        searches.MapPost("/", AddSearchAsync).RequireRateLimiting(WritePolicy);
        searches.MapPatch("/{id:guid}", UpdateSearchAsync).RequireRateLimiting(WritePolicy);
        searches.MapDelete("/{id:guid}", RemoveSearchAsync).RequireRateLimiting(WritePolicy);

        app.MapGet("/search/v1/listings/{listingId:guid}/wanted-matches", WantedMatchesAsync)
            .RequirePermission(Permissions.WantedUse).AddEndpointFilter(NoStore).RequireRateLimiting(WantedMatchesPolicy);
        return app;
    }

    /// <summary>Per signed-in user (the token subject), from <c>Alerts:ReadsPerMinute</c> and <c>Alerts:WritesPerMinute</c>.</summary>
    public static IServiceCollection AddSavedRateLimits(this IServiceCollection services) =>
        services.Configure<RateLimiterOptions>(limiter =>
        {
            limiter.AddPolicy(ReadPolicy, c => PerUser(c, "sr", c.RequestServices.GetRequiredService<AlertOptions>().ReadsPerMinute));
            limiter.AddPolicy(WritePolicy, c => PerUser(c, "sw", c.RequestServices.GetRequiredService<AlertOptions>().WritesPerMinute));
            limiter.AddPolicy(WantedMatchesPolicy, c => PerUser(c, "wm", c.RequestServices.GetRequiredService<AlertOptions>().WantedMatchesPerMinute));
        });

    private static RateLimitPartition<string> PerUser(HttpContext context, string policy, int permits)
    {
        var subject = context.User.FindFirst(KeycloakClaims.Subject)?.Value;
        var key = subject is not null ? $"{policy}:u:{subject}" : $"{policy}:ip:{ClientAddress.Key(context.Connection.RemoteIpAddress)}";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    }

    private static async ValueTask<object?> NoStore(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(context).ConfigureAwait(false);
    }

    private static Guid UserId(ICurrentUser user) => user.Id ?? throw new InvalidOperationException("The permission policy admits signed-in users only.");

    private static async Task<Results<Ok<SavedListingsResponse>, ProblemHttpResult>> ListListingsAsync(ICurrentUser user, SavedService saved, string? cursor, CancellationToken cancellationToken)
    {
        SavedListingPage page;
        try
        {
            page = await saved.SavedListingsAsync(UserId(user), cursor, cancellationToken).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return SearchEndpoints.Problem(StatusCodes.Status400BadRequest, "search.invalid_cursor", "The cursor is invalid.");
        }

        return TypedResults.Ok(new SavedListingsResponse(
            [.. page.Items.Select(i => new SavedListingResponse(i.ListingId, i.SavedAt, i.Item is not null, i.Item is { } item ? SearchResultItem.From(item) : null))],
            page.NextCursor));
    }

    private static async Task<Ok<SavedListingIdsResponse>> ListingIdsAsync(ICurrentUser user, SavedService saved, CancellationToken cancellationToken) =>
        TypedResults.Ok(new SavedListingIdsResponse(await saved.SavedListingIdsAsync(UserId(user), cancellationToken).ConfigureAwait(false)));

    private static async Task<Results<NoContent, ProblemHttpResult>> SaveListingAsync(Guid listingId, ICurrentUser user, SavedService saved, CancellationToken cancellationToken) =>
        await saved.SaveListingAsync(UserId(user), listingId, cancellationToken).ConfigureAwait(false) switch
        {
            SaveOutcome.Saved => TypedResults.NoContent(),
            SaveOutcome.NotFound => SearchEndpoints.Problem(StatusCodes.Status404NotFound, "search.listing_not_found", "The listing is not live."),
            SaveOutcome.LimitReached => SearchEndpoints.Problem(StatusCodes.Status409Conflict, "search.saved_listings_limit", "You have saved the most rooms allowed. Remove one first."),
            _ => AccountClosed(),
        };

    private static async Task<NoContent> RemoveListingAsync(Guid listingId, ICurrentUser user, SavedService saved, CancellationToken cancellationToken)
    {
        await saved.RemoveListingAsync(UserId(user), listingId, cancellationToken).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<SavedSearchesResponse>> ListSearchesAsync(ICurrentUser user, SavedService saved, CancellationToken cancellationToken) =>
        TypedResults.Ok(new SavedSearchesResponse([.. (await saved.SavedSearchesAsync(UserId(user), cancellationToken).ConfigureAwait(false)).Select(SavedSearchResponse.From)]));

    private static async Task<Results<Created<SavedSearchResponse>, ProblemHttpResult>> AddSearchAsync(HttpRequest request, ICurrentUser user, SavedService saved, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync(request, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        var result = await saved.AddSavedSearchAsync(UserId(user), body!.ToInput(), cancellationToken).ConfigureAwait(false);
        return result.Outcome switch
        {
            SaveOutcome.Saved => TypedResults.Created($"/search/v1/saved-searches/{result.Value!.Id}", SavedSearchResponse.From(result.Value)),
            SaveOutcome.Invalid => Invalid(result.Errors!),
            SaveOutcome.LimitReached => SearchEndpoints.Problem(StatusCodes.Status409Conflict, "search.saved_searches_limit", "You have saved the most searches allowed. Delete one first."),
            _ => AccountClosed(),
        };
    }

    private static async Task<Results<Ok<SavedSearchResponse>, ProblemHttpResult>> UpdateSearchAsync(Guid id, HttpRequest request, ICurrentUser user, SavedService saved, CancellationToken cancellationToken)
    {
        var (body, problem) = await ReadAsync(request, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return problem;
        }

        var result = await saved.UpdateSavedSearchAsync(UserId(user), id, body!.ToInput(), cancellationToken).ConfigureAwait(false);
        return result.Outcome switch
        {
            SaveOutcome.Saved => TypedResults.Ok(SavedSearchResponse.From(result.Value!)),
            SaveOutcome.Invalid => Invalid(result.Errors!),
            _ => NotFound(),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RemoveSearchAsync(Guid id, ICurrentUser user, SavedService saved, CancellationToken cancellationToken) =>
        await saved.RemoveSavedSearchAsync(UserId(user), id, cancellationToken).ConfigureAwait(false) ? TypedResults.NoContent() : NotFound();

    private static async Task<Results<Ok<WantedMatchesResponse>, ProblemHttpResult>> WantedMatchesAsync(Guid listingId, ICurrentUser user, IWantedMatchQuery matches, CancellationToken cancellationToken) =>
        await matches.MatchListingAsync(UserId(user), listingId, cancellationToken).ConfigureAwait(false) is { } ids
            ? TypedResults.Ok(new WantedMatchesResponse(ids))
            : SearchEndpoints.Problem(StatusCodes.Status404NotFound, "search.listing_not_found", "No live listing of yours has this ID.");

    /// <summary>Strict: unknown fields and wrong types answer 400, as for a search filter.</summary>
    private static async Task<(SavedSearchBody? Body, ProblemHttpResult? Problem)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return (null, SearchEndpoints.Problem(StatusCodes.Status415UnsupportedMediaType, "search.json_required", "Send the saved search as application/json."));
        }

        if (request.ContentLength > MaxBodyBytes)
        {
            return (null, SearchEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, "search.body_too_large", "The saved search is too large."));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return (null, SearchEndpoints.Problem(StatusCodes.Status413PayloadTooLarge, "search.body_too_large", "The saved search is too large."));
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            var body = JsonSerializer.Deserialize<SavedSearchBody>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), SearchJson.Options);
            return body is null ? (null, Invalid(new Dictionary<string, string[]> { ["$"] = ["An object is required."] })) : (body, null);
        }
        catch (JsonException ex)
        {
            var path = string.IsNullOrEmpty(ex.Path) ? "$" : ex.Path.Length <= 80 ? ex.Path : ex.Path[..80] + "…";
            return (null, Invalid(new Dictionary<string, string[]> { [path] = ["Unknown field, wrong type or malformed JSON."] }));
        }
    }

    private static ProblemHttpResult Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The saved search is invalid.", extensions: new Dictionary<string, object?>
        {
            ["code"] = "search.invalid_saved_search",
            ["errors"] = errors,
        });

    private static ProblemHttpResult NotFound() => SearchEndpoints.Problem(StatusCodes.Status404NotFound, "search.saved_search_not_found", "No saved search of yours has this ID.");

    private static ProblemHttpResult AccountClosed() => SearchEndpoints.Problem(StatusCodes.Status403Forbidden, "search.account_closed", "This account was deleted.");
}

internal sealed record SavedSearchBody(string? Name, SearchFilter? Filter, string? Frequency, bool? AlertsEnabled)
{
    public SavedSearchInput ToInput() => new(Name, Filter, Frequency, AlertsEnabled);
}

internal sealed record SavedListingResponse(Guid ListingId, DateTimeOffset SavedAt, bool Available, SearchResultItem? Listing);

internal sealed record SavedListingsResponse(IReadOnlyList<SavedListingResponse> Items, string? NextCursor);

internal sealed record SavedListingIdsResponse(IReadOnlyList<Guid> Ids);

internal sealed record SavedSearchResponse(Guid Id, string Name, SearchFilter Filter, string Frequency, bool AlertsEnabled, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static SavedSearchResponse From(SavedSearchView v) => new(v.Id, v.Name, v.Filter, v.Frequency, v.AlertsEnabled, v.CreatedAt, v.UpdatedAt);
}

internal sealed record SavedSearchesResponse(IReadOnlyList<SavedSearchResponse> Items);

internal sealed record WantedMatchesResponse(IReadOnlyList<Guid> RequestIds);
