using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Core.Api.Listings;

/// <summary>Per-user limits for drafts, publishing and photo uploads (configuration section <c>ListingRateLimits</c>).</summary>
public sealed class ListingRateLimitOptions
{
    public const string SectionName = "ListingRateLimits";

    /// <summary>Draft saves per minute (the app autosaves a few seconds after the last change).</summary>
    [Range(1, 10_000)]
    public int DraftWritesPerMinute { get; set; } = 60;

    [Range(1, 10_000)]
    public int PublishesPerHour { get; set; } = 20;

    [Range(1, 10_000)]
    public int UploadsPerHour { get; set; } = 120;

    /// <summary>
    /// Postal-code lookups per member per minute and per day (ad wizard only). Together with sign-in they keep the
    /// postal table from being enumerated (K-25, THREAT_MODEL T-20).
    /// </summary>
    [Range(1, 10_000)]
    public int PostalLookupsPerMinute { get; set; } = 20;

    [Range(1, 100_000)]
    public int PostalLookupsPerDay { get; set; } = 200;

    /// <summary>Points for a search by postal code, per address (anonymous; the website asks from one address for all its visitors, K-85).</summary>
    [Range(1, 10_000)]
    public int SearchPointsPerMinute { get; set; } = 20;

    [Range(1, 100_000)]
    public int SearchPointsPerDay { get; set; } = 200;

    /// <summary>
    /// Ads opened per member, else per address (IPv6: its network), so that the whole catalogue cannot be copied in one go
    /// (K-87). Generous, because many phones can share one address.
    /// </summary>
    [Range(1, 100_000)]
    public int DetailsPerMinute { get; set; } = 120;

    [Range(1, 1_000_000)]
    public int DetailsPerDay { get; set; } = 3000;

    /// <summary>
    /// Photos per minute and member, else per address. One screen of results loads many, and phones of one mobile
    /// network can share an address, so this only stops a flood (T-117).
    /// </summary>
    [Range(1, 1_000_000)]
    public int PhotosPerMinute { get; set; } = 1200;

    /// <summary>Share taps counted per minute and caller (user, else address), Phase 14 statistics.</summary>
    [Range(1, 10_000)]
    public int SharesPerMinute { get; set; } = 30;
}

/// <summary>
/// The ad wizard's drafts (API_DESIGN.md §6.1, Phase 13): <c>/listings/v1/drafts</c>. A valid token with
/// <c>listing.manage</c>; the advertiser is the token's subject. A draft is a document saved as often as the app likes
/// (a version number guards against two devices overwriting each other); publishing creates the listing.
/// </summary>
internal static class DraftEndpoints
{
    public const string WritePolicy = "listing-write";
    public const string PublishPolicy = "listing-publish";
    public const string UploadPolicy = "media-upload";
    public const string PhotoPolicy = "media-photo";
    public const string SharePolicy = "listing-share";
    public const string DetailPolicy = "listing-detail";
    public const string PostalLookupPolicy = "location-postal-lookup";
    public const string SearchPointPolicy = "location-search-point";

    /// <summary>The document limit plus room for the envelope.</summary>
    private const int MaxBodyBytes = DraftDocuments.MaxBytes + 1024;

    public static IEndpointRouteBuilder MapDraftEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/listings/v1/drafts").WithTags("Listings").RequirePermission(Permissions.ListingManage);
        // Drafts carry the decrypted unit number: never stored by any cache.
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        group.MapGet("/", ListAsync).WithName("ListMyDrafts");
        group.MapPost("/", CreateAsync).WithName("CreateDraft").RequireTerms().RequireRateLimiting(WritePolicy);
        group.MapGet("/{id:guid}", GetAsync).WithName("GetDraft");
        group.MapPut("/{id:guid}", SaveAsync).WithName("SaveDraft").RequireRateLimiting(WritePolicy);
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteDraft").RequireRateLimiting(WritePolicy);
        group.MapPost("/{id:guid}/check", CheckAsync).WithName("CheckDraft").RequireRateLimiting(WritePolicy);
        group.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishDraft").RequireTerms().RequireRateLimiting(PublishPolicy);
        return app;
    }

    public static WebApplicationBuilder AddListingRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<ListingRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(ListingRateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(WritePolicy, c => PerUser(c, "lw", Limits(c).DraftWritesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(PublishPolicy, c => PerUser(c, "lp", Limits(c).PublishesPerHour, TimeSpan.FromHours(1)));
            limiter.AddPolicy(UploadPolicy, c => PerUser(c, "mu", Limits(c).UploadsPerHour, TimeSpan.FromHours(1)));
            limiter.AddPolicy(PhotoPolicy, c => PerUser(c, "mp", Limits(c).PhotosPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(SharePolicy, c => PerUser(c, "ls", Limits(c).SharesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(PostalLookupPolicy, c => PerMinuteAndDay(c, "pl", Limits(c).PostalLookupsPerMinute, Limits(c).PostalLookupsPerDay));
            limiter.AddPolicy(DetailPolicy, c => PerMinuteAndDay(c, "ld", Limits(c).DetailsPerMinute, Limits(c).DetailsPerDay));
            limiter.AddPolicy(SearchPointPolicy, c => PerMinuteAndDay(c, "sp", Limits(c).SearchPointsPerMinute, Limits(c).SearchPointsPerDay));
        });
        return builder;
    }

    /// <summary>
    /// What a document may hold. <c>Listing:MaxPhotos</c> is checked on publishing and editing: after an administrator lowers
    /// it, a draft with more photos can still be saved while its owner removes some.
    /// </summary>
    internal const int StoredPhotos = ShweEain.Listing.Domain.Listing.MaxPhotos;

    private static ListingRateLimitOptions Limits(HttpContext context) => context.RequestServices.GetRequiredService<IOptions<ListingRateLimitOptions>>().Value;

    /// <summary>A per-minute and a per-day window for the same member, or address when nobody is signed in: both must have room.</summary>
    internal static RateLimitPartition<string> PerMinuteAndDay(HttpContext context, string policy, int perMinute, int perDay)
    {
        var subject = context.User.FindFirst(KeycloakClaims.Subject)?.Value;
        var key = subject is not null ? $"{policy}:u:{subject}" : $"{policy}:ip:{ClientAddress.Key(context.Connection.RemoteIpAddress)}";
        return RateLimitPartition.Get(key, _ => RateLimiter.CreateChained(
            new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }),
            new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions { PermitLimit = perDay, Window = TimeSpan.FromDays(1), QueueLimit = 0 })));
    }

    internal static RateLimitPartition<string> PerUser(HttpContext context, string policy, int permits, TimeSpan window)
    {
        var subject = context.User.FindFirst(KeycloakClaims.Subject)?.Value;
        var key = subject is not null ? $"{policy}:u:{subject}" : $"{policy}:ip:{ClientAddress.Key(context.Connection.RemoteIpAddress)}";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = window, QueueLimit = 0 });
    }

    private static Task<IResult> ListAsync(ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var drafts = await listings.ListDraftsAsync(ProfileEndpoints.UserId(user), cancellationToken).ConfigureAwait(false);
            return Json(new DraftListResponse([.. drafts.Select(d => new DraftSummaryResponse(d.Id, d.Version, d.TitleMy, d.TitleEn, d.Step, d.CoverPhotoId, d.UpdatedAt))]));
        });

    private static async Task<IResult> CreateAsync(HttpRequest request, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        var (body, errors) = await ReadAsync(request, requireVersion: false, StoredPhotos, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Invalid(errors);
        }

        return await HandleAsync(async () =>
        {
            var view = await listings.CreateDraftDocumentAsync(ProfileEndpoints.UserId(user), body.Value.Document, cancellationToken).ConfigureAwait(false);
            return Json(DraftResponse.From(view), StatusCodes.Status201Created, $"/listings/v1/drafts/{view.Id}");
        }).ConfigureAwait(false);
    }

    private static Task<IResult> GetAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () => await listings.GetDraftAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } view
            ? Json(DraftResponse.From(view))
            : DraftNotFound());

    private static async Task<IResult> SaveAsync(Guid id, HttpRequest request, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        var (body, errors) = await ReadAsync(request, requireVersion: true, StoredPhotos, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Invalid(errors);
        }

        return await HandleAsync(async () => Json(DraftResponse.From(
            await listings.SaveDraftAsync(ProfileEndpoints.UserId(user), id, body.Value.Version!.Value, body.Value.Document, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false);
    }

    private static Task<IResult> DeleteAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () => await listings.DeleteDraftDocumentAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false)
            ? TypedResults.NoContent()
            : DraftNotFound());

    private static Task<IResult> CheckAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var check = await listings.CheckDraftAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false);
            return Json(new DraftCheckResponse(check.CanPublish, check.WillBeReviewed, [.. check.Problems.Select(ProblemItem.From)], [.. check.ReviewReasons.Select(WireText.Of)]));
        });

    private static async Task<IResult> PublishAsync(Guid id, HttpRequest request, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var doc = await JsonBody.ReadObjectAsync(request, 1024, errors, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return Invalid(errors);
        }

        int? version = null;
        foreach (var member in doc.RootElement.EnumerateObject())
        {
            if (member.Name == "version" && member.Value.ValueKind == JsonValueKind.Number && member.Value.TryGetInt32(out var v) && v >= 0)
            {
                version = v;
            }
            else
            {
                errors[member.Name] = [member.Name == "version" ? "A non-negative integer." : "Unknown field."];
            }
        }

        if (version is null || errors.Count > 0)
        {
            errors.TryAdd("version", ["The draft version you last saved is required."]);
            return Invalid(errors);
        }

        return await HandleAsync(async () =>
        {
            var published = await listings.PublishDraftAsync(ProfileEndpoints.UserId(user), id, version.Value, cancellationToken).ConfigureAwait(false);
            return Json(
                new PublishedResponse(published.ListingId, WireText.Of(published.State), [.. published.ReviewReasons.Select(WireText.Of)]),
                StatusCodes.Status201Created,
                $"/listings/v1/listings/{published.ListingId}");
        }).ConfigureAwait(false);
    }

    /// <summary><c>{ "data": {…} }</c> to create, <c>{ "version": n, "data": {…} }</c> to save.</summary>
    private static async Task<((int? Version, DraftDocument Document)? Body, Dictionary<string, string[]> Errors)> ReadAsync(
        HttpRequest request, bool requireVersion, int maxPhotos, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var doc = await JsonBody.ReadObjectAsync(request, MaxBodyBytes, errors, cancellationToken).ConfigureAwait(false);
        if (doc is null)
        {
            return (null, errors);
        }

        int? version = null;
        string? data = null;
        foreach (var member in doc.RootElement.EnumerateObject())
        {
            switch (member.Name)
            {
                case "version" when requireVersion && member.Value.ValueKind == JsonValueKind.Number && member.Value.TryGetInt32(out var v) && v >= 0:
                    version = v;
                    break;
                case "data" when member.Value.ValueKind == JsonValueKind.Object:
                    data = member.Value.GetRawText();
                    break;
                case "version" or "data":
                    errors[member.Name] = [member.Name == "data" ? "A JSON object." : requireVersion ? "A non-negative integer." : "Not allowed when creating."];
                    break;
                default:
                    errors[member.Name] = ["Unknown field."];
                    break;
            }
        }

        if (requireVersion && version is null)
        {
            errors.TryAdd("version", ["The version you last loaded is required."]);
        }

        if (data is null)
        {
            errors.TryAdd("data", ["The draft document is required."]);
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        var document = DraftDocuments.Parse(data!, maxPhotos, out var documentErrors);
        return document is null ? (null, documentErrors) : ((version, document), errors);
    }

    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (DraftIncompleteException ex)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "The draft cannot be published yet.",
                extensions: new Dictionary<string, object?> { ["code"] = "listing.publish_blocked", ["problems"] = ex.Problems.Select(ProblemItem.From).ToList() });
        }
        catch (ListingDomainException ex)
        {
            return ex.Code switch
            {
                "listing.draft_not_found" or "listing.not_found" => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, ex.Code, ex.Message),
                "listing.advertiser_required" => ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, ex.Code, ex.Message),
                "listing.draft_limit" or "listing.draft_version_conflict" or "listing.concurrent_change" or "listing.offer_already_live"
                    => ProfileEndpoints.Problem(StatusCodes.Status409Conflict, ex.Code, ex.Message),
                _ => ProfileEndpoints.Problem(StatusCodes.Status400BadRequest, ex.Code, ex.Message),
            };
        }
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult DraftNotFound() => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "listing.draft_not_found", "Draft not found.");

    private static Microsoft.AspNetCore.Http.HttpResults.ValidationProblem Invalid(Dictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "listing.invalid_request" });

    /// <summary>Draft bodies use the document's own JSON rules (snake_case enum values, nulls left out).</summary>
    private static IResult Json<T>(T value, int status = StatusCodes.Status200OK, string? location = null)
    {
        var result = Results.Json(value, DraftDocuments.Json, statusCode: status);
        return location is null ? result : new LocationResult(result, location);
    }

    private sealed class LocationResult(IResult inner, string location) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.Location = location;
            return inner.ExecuteAsync(httpContext);
        }
    }
}

internal sealed record DraftResponse(Guid Id, int Version, DraftDocument Data, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static DraftResponse From(DraftView view) => new(view.Id, view.Version, view.Document, view.CreatedAt, view.UpdatedAt);
}

internal sealed record DraftSummaryResponse(Guid Id, int Version, string? TitleMy, string? TitleEn, int? Step, Guid? CoverPhotoId, DateTimeOffset UpdatedAt);

internal sealed record DraftListResponse(IReadOnlyList<DraftSummaryResponse> Items);

internal sealed record ProblemItem(string Code, string Message, string? Field)
{
    public static ProblemItem From(DraftProblem p) => new(p.Code, p.Message, p.Field);
}

internal sealed record DraftCheckResponse(bool CanPublish, bool WillBeReviewed, IReadOnlyList<ProblemItem> Problems, IReadOnlyList<string> ReviewReasons);

internal sealed record PublishedResponse(Guid ListingId, string State, IReadOnlyList<string> ReviewReasons);

/// <summary>Reads a JSON object body of at most a given size, in chunks, so a large body is never buffered.</summary>
internal static class JsonBody
{
    public static async Task<JsonDocument?> ReadObjectAsync(HttpRequest request, int maxBytes, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        var tooLarge = $"The body may be at most {maxBytes} bytes.";
        if (request.ContentLength > maxBytes)
        {
            errors["body"] = [tooLarge];
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                errors["body"] = [tooLarge];
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            var doc = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                return doc;
            }

            doc.Dispose();
        }
        catch (JsonException)
        {
        }

        errors["body"] = ["A JSON object is required."];
        return null;
    }
}
