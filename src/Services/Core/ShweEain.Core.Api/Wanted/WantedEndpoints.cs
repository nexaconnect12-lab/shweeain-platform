using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Admin;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Wanted;

/// <summary>Per-user limits for reading Wanted ads of others (configuration section <c>WantedRateLimits</c>).</summary>
public sealed class WantedRateLimitOptions
{
    public const string SectionName = "WantedRateLimits";

    /// <summary>
    /// Reads per minute per user (browse, detail, match, own ads, moderation; per IP address for the anonymous
    /// lifestyle list). It slows copying but cannot stop a signed-in account from reading every ad over time (T-67).
    /// </summary>
    [Range(1, 10_000)]
    public int ReadsPerMinute { get; set; } = 30;
}

/// <summary>
/// Room Wanted and roommate ads (API_DESIGN.md §6.5, Phase 15, ADR-0015). Signed-in users only (<c>wanted.use</c>):
/// ads are never public, never cached (<c>no-store</c>) and never show who posted them; contact comes with messaging
/// (Phase 17). Writes share the listing write and publish limits.
/// </summary>
internal static partial class WantedEndpoints
{
    public const string ReadPolicy = "wanted-read";

    /// <summary>A request body is small: criteria, two descriptions and some keys.</summary>
    private const long MaxBodyBytes = 32 * 1024;

    public static WebApplicationBuilder AddWantedRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<WantedRateLimitOptions>()
            .Bind(builder.Configuration.GetSection(WantedRateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddRateLimiter(limiter => limiter.AddPolicy(ReadPolicy, c =>
            DraftEndpoints.PerUser(c, "wr", c.RequestServices.GetRequiredService<IOptions<WantedRateLimitOptions>>().Value.ReadsPerMinute, TimeSpan.FromMinutes(1))));
        return builder;
    }

    public static IEndpointRouteBuilder MapWantedEndpoints(this IEndpointRouteBuilder app)
    {
        // Reference data: not personal, the same for everyone.
        app.MapGet("/wanted/v1/lifestyle-options", LifestyleAsync).WithTags("Wanted").WithName("ListLifestyleOptions").RequireRateLimiting(ReadPolicy);

        var others = app.MapGroup("/wanted/v1/requests").WithTags("Wanted").RequirePermission(Permissions.WantedUse).RequireRateLimiting(ReadPolicy);
        others.AddEndpointFilter(NoStore);
        others.MapGet("/", BrowseAsync).WithName("BrowseWantedAds");
        others.MapGet("/batch", BatchAsync).WithName("GetWantedAdsBatch");
        others.MapGet("/{id:guid}", GetAsync).WithName("GetWantedAd");

        var mine = app.MapGroup("/wanted/v1/my-requests").WithTags("Wanted").RequirePermission(Permissions.WantedUse);
        mine.AddEndpointFilter(NoStore);
        mine.MapGet("/", ListMineAsync).WithName("ListMyWantedAds").RequireRateLimiting(ReadPolicy);
        mine.MapGet("/{id:guid}", GetMineAsync).WithName("GetMyWantedAd").RequireRateLimiting(ReadPolicy);
        mine.MapPost("/", PostAsync).WithName("PostWantedAd").RequireTerms().RequireRateLimiting(DraftEndpoints.PublishPolicy).WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        mine.MapPut("/{id:guid}", EditAsync).WithName("EditMyWantedAd").RequireTerms().RequireRateLimiting(DraftEndpoints.WritePolicy).WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        mine.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteMyWantedAd").RequireRateLimiting(DraftEndpoints.WritePolicy);
        mine.MapPost("/{id:guid}/pause", (Guid id, ICurrentUser user, WantedService s, CancellationToken ct) =>
            CommandAsync(() => s.PauseAsync(ProfileEndpoints.UserId(user), id, ct))).WithName("PauseMyWantedAd").RequireRateLimiting(DraftEndpoints.WritePolicy);
        mine.MapPost("/{id:guid}/resume", (Guid id, ICurrentUser user, WantedService s, CancellationToken ct) =>
            Unverified(user) ?? CommandAsync(() => s.ResumeAsync(ProfileEndpoints.UserId(user), id, ct))).WithName("ResumeMyWantedAd").RequireRateLimiting(DraftEndpoints.WritePolicy);
        mine.MapPost("/{id:guid}/mark-found", (Guid id, ICurrentUser user, WantedService s, CancellationToken ct) =>
            CommandAsync(() => s.MarkFoundAsync(ProfileEndpoints.UserId(user), id, ct))).WithName("MarkMyWantedAdFound").RequireRateLimiting(DraftEndpoints.WritePolicy);
        mine.MapPost("/{id:guid}/archive", (Guid id, ICurrentUser user, WantedService s, CancellationToken ct) =>
            CommandAsync(() => s.ArchiveAsync(ProfileEndpoints.UserId(user), id, ct))).WithName("ArchiveMyWantedAd").RequireRateLimiting(DraftEndpoints.WritePolicy);
        mine.MapPost("/{id:guid}/resubmit", (Guid id, ICurrentUser user, WantedService s, CancellationToken ct) =>
            Unverified(user) ?? CommandAsync(() => s.ResubmitAsync(ProfileEndpoints.UserId(user), id, ct))).WithName("ResubmitMyWantedAd").RequireTerms().RequireRateLimiting(DraftEndpoints.PublishPolicy);
        mine.MapPost("/{id:guid}/repost", RepostAsync).WithName("RepostMyWantedAd").RequireTerms().RequireRateLimiting(DraftEndpoints.PublishPolicy).WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));

        // Moderation moved to the admin API in Phase 20 (ADR-0018): reasons, the audit log and notices to the poster.
        var moderation = app.MapAdminGroup("/wanted", "Moderation");
        moderation.MapGet("/", ModerationSearchAsync).RequirePermission(Permissions.WantedModerate).WithName("SearchWantedAdsForModeration");
        moderation.MapGet("/review", ModerationListAsync).RequirePermission(Permissions.WantedModerate).WithName("ListWantedAdsInReview");
        moderation.MapGet("/{id:guid}", ModerationGetAsync).RequirePermission(Permissions.ReportsView).WithName("GetWantedAdForModeration");
        moderation.MapPost("/{id:guid}/approve", (Guid id, ICurrentUser user, HttpContext http, WantedService s, AdminService admin, CancellationToken ct) =>
            AdminEndpoints.HandleAsync(() => DecideAsync(user, http, async actor =>
            {
                await s.ApproveAsync(id, actor.Id, ct).ConfigureAwait(false);
                await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.WantedApproved, "wanted_request", id.ToString(), CorrelationId: actor.CorrelationId), ct).ConfigureAwait(false);
            }))).RequirePermission(Permissions.WantedModerate).WithName("ApproveWantedAd");
        moderation.MapPost("/{id:guid}/reject", (Guid id, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, WantedService s, AdminService admin, ModerationNotices notices, CancellationToken ct) =>
            DecideWithReasonAsync(id, body, user, http, s, admin, notices, "rejected", AuditActions.WantedRejected, moderator => s.RejectAsync(id, moderator, ct), ct))
            .RequirePermission(Permissions.WantedModerate).WithName("RejectWantedAd").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        moderation.MapPost("/reject", (BulkRejectRequest body, ICurrentUser user, HttpContext http, BulkRejection bulk, CancellationToken ct) =>
            bulk.RunAsync(body, user, http, (services, id, actor, reason, note, itemCt) =>
            {
                var s = services.GetRequiredService<WantedService>();
                return ApplyWithReasonAsync(id, actor, reason, note, s, services.GetRequiredService<AdminService>(), services.GetRequiredService<ModerationNotices>(),
                    "rejected", AuditActions.WantedRejected, moderator => s.RejectAsync(id, moderator, itemCt), itemCt);
            }, ct))
            .RequirePermission(Permissions.WantedModerate).WithName("RejectWantedAds").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        moderation.MapPost("/{id:guid}/remove", (Guid id, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, WantedService s, AdminService admin, ModerationNotices notices, CancellationToken ct) =>
            DecideWithReasonAsync(id, body, user, http, s, admin, notices, "removed", AuditActions.WantedRemoved, moderator => s.RemoveAsync(id, moderator, ct), ct))
            .RequirePermission(Permissions.WantedModerate).WithName("RemoveWantedAd").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        return app;
    }

    private static async ValueTask<object?> NoStore(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(context).ConfigureAwait(false);
    }

    private static async Task<IResult> LifestyleAsync(HttpContext http, WantedService wanted, CancellationToken cancellationToken)
    {
        var items = await wanted.GetLifestyleOptionsAsync(cancellationToken).ConfigureAwait(false);
        http.Response.Headers.CacheControl = "public, max-age=3600";
        return TypedResults.Ok(new LifestyleListResponse([.. items.Select(i => new LifestyleOptionResponse(i.Key, new NameResponse(i.NameEn, i.NameMy), i.IsActive))]));
    }

    private static Task<IResult> BrowseAsync(
        ICurrentUser user, WantedService wanted, WantedOptions options, string? kind, string? station, string? basis, decimal? price, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var kinds = ParseList<WantedKind>(kind, "kind", errors);
        var stations = new List<int>();
        foreach (var part in Split(station))
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 && stations.Count < options.MaxStations)
            {
                stations.Add(id);
            }
            else
            {
                errors["station"] = [$"Up to {options.MaxStations} station IDs, separated by commas."];
            }
        }

        PriceBasis? priceBasis = null;
        if (basis is not null || price is not null)
        {
            if (!Wire.TryParse<PriceBasis>(basis, out var b) || price is not > 0 || price > Budget.MaxAmount)
            {
                errors["price"] = [$"Give basis and price together; price is more than 0 and at most {Budget.MaxAmount}."];
            }
            else
            {
                priceBasis = b;
            }
        }

        var (freshAt, lastId) = DecodeCursor(cursor, errors);
        if (errors.Count > 0)
        {
            return Task.FromResult<IResult>(Invalid(errors));
        }

        var query = new WantedBrowseQuery(kinds, stations, priceBasis, priceBasis is null ? null : price, freshAt, lastId, limit ?? options.BrowsePageSize);
        return HandleAsync(async () =>
        {
            var page = await wanted.BrowseAsync(ProfileEndpoints.UserId(user), query, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new WantedPageResponse(
                [.. page.Items.Select(WantedResponse.From)],
                page.NextFreshAt is { } at && page.NextId is { } next ? EncodeCursor(at, next) : null));
        });
    }

    private static Task<IResult> GetAsync(Guid id, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken) =>
        HandleAsync(async () => await wanted.GetAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } view
            ? TypedResults.Ok(WantedResponse.From(view))
            : NotFound());

    /// <summary>
    /// <c>GET /wanted/v1/requests/batch?ids=a,b,c</c>: the visible requests among the IDs, in their order. The app uses
    /// it for the requests the Search service matched to one of the caller's listings (ADR-0016).
    /// </summary>
    private static Task<IResult> BatchAsync(string? ids, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken)
    {
        var parsed = new List<Guid>();
        foreach (var part in (ids ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Guid.TryParse(part, out var id) || id == Guid.Empty)
            {
                return Task.FromResult<IResult>(Invalid(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["ids"] = ["Comma-separated request IDs."] }));
            }

            parsed.Add(id);
        }

        return HandleAsync(async () => TypedResults.Ok(new WantedListResponse(
            [.. (await wanted.GetBatchAsync(ProfileEndpoints.UserId(user), parsed, cancellationToken).ConfigureAwait(false)).Select(WantedResponse.From)])));
    }

    private static Task<IResult> ListMineAsync(ICurrentUser user, WantedService wanted, CancellationToken cancellationToken) =>
        HandleAsync(async () => TypedResults.Ok(new MyWantedListResponse(
            [.. (await wanted.ListMineAsync(ProfileEndpoints.UserId(user), cancellationToken).ConfigureAwait(false)).Select(MyWantedResponse.From)])));

    private static Task<IResult> GetMineAsync(Guid id, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken) =>
        HandleAsync(async () => await wanted.GetMineAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } view
            ? TypedResults.Ok(MyWantedResponse.From(view))
            : NotFound());

    private static async Task<IResult> PostAsync(HttpRequest http, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken)
    {
        if (Unverified(user) is { } refused)
        {
            return await refused.ConfigureAwait(false);
        }

        var (body, errors) = await ReadAsync<WantedBody>(http, optional: false, cancellationToken).ConfigureAwait(false);
        var request = body?.ToRequest(errors);
        if (request is null || errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await HandleAsync(async () =>
        {
            var view = await wanted.PostAsync(ProfileEndpoints.UserId(user), request, cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/wanted/v1/my-requests/{view.Ad.Id}", MyWantedResponse.From(view));
        }).ConfigureAwait(false);
    }

    private static async Task<IResult> EditAsync(Guid id, HttpRequest http, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken)
    {
        if (Unverified(user) is { } refused)
        {
            return await refused.ConfigureAwait(false);
        }

        var (body, errors) = await ReadAsync<WantedBody>(http, optional: false, cancellationToken).ConfigureAwait(false);
        var request = body?.ToRequest(errors);
        if (body is not null && body.Version is not >= 1)
        {
            errors["version"] = ["The version the change was made on."];
        }

        if (request is null || errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await HandleAsync(async () =>
        {
            var edited = await wanted.EditAsync(ProfileEndpoints.UserId(user), id, body!.Version!.Value, request, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new WantedEditedResponse(MyWantedResponse.From(edited.Ad), edited.HeldForReview));
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Changing or showing an ad again needs a verified email address, like posting (Phase 15 security review L2).
    /// </summary>
    private static Task<IResult>? Unverified(ICurrentUser user) => user.EmailVerified
        ? null
        : Task.FromResult<IResult>(ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, "wanted.email_unverified", "Verify your email address first."));

    private static readonly JsonSerializerOptions StrictJson = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    /// <summary>
    /// Reads a body of at most <see cref="MaxBodyBytes"/> strictly: unknown fields and values of the wrong type are
    /// refused with a field error, like the other write endpoints (Phase 15 security review M2).
    /// </summary>
    private static async Task<(T? Body, Dictionary<string, string[]> Errors)> ReadAsync<T>(HttpRequest request, bool optional, CancellationToken cancellationToken)
        where T : class
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var tooLarge = $"The body may be at most {MaxBodyBytes} bytes.";
        if (request.ContentLength > MaxBodyBytes)
        {
            errors["body"] = [tooLarge];
            return (null, errors);
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                errors["body"] = [tooLarge];
                return (null, errors);
            }

            buffer.Write(chunk, 0, read);
        }

        if (buffer.Length == 0)
        {
            if (!optional)
            {
                errors["body"] = ["A JSON object is required."];
            }

            return (null, errors);
        }

        try
        {
            var body = JsonSerializer.Deserialize<T>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), StrictJson);
            if (body is null)
            {
                errors["body"] = ["A JSON object is required."];
            }

            return (body, errors);
        }
        catch (JsonException e)
        {
            var field = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "body" : e.Path.TrimStart('$', '.');
            errors[field] = ["An unknown field, a value of the wrong type, or JSON that is not valid."];
            return (null, errors);
        }
    }

    private static Task<IResult> DeleteAsync(Guid id, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            await wanted.DeleteAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        });

    /// <summary><c>{ "moveIn": "yyyy-MM-dd" }</c>: the owner confirms the move-in date (not needed for an existing tenant's ad).</summary>
    private static async Task<IResult> RepostAsync(Guid id, HttpRequest http, ICurrentUser user, WantedService wanted, CancellationToken cancellationToken)
    {
        if (Unverified(user) is { } refused)
        {
            return await refused.ConfigureAwait(false);
        }

        var (body, errors) = await ReadAsync<RepostBody>(http, optional: true, cancellationToken).ConfigureAwait(false);
        DateOnly? moveIn = null;
        if (body?.MoveIn is { } text)
        {
            if (DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                moveIn = date;
            }
            else
            {
                errors["moveIn"] = ["A date as yyyy-MM-dd."];
            }
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await CommandAsync(() => wanted.RepostAsync(ProfileEndpoints.UserId(user), id, moveIn, cancellationToken)).ConfigureAwait(false);
    }

    private static Task<IResult> CommandAsync(Func<Task<MyWantedView>> command) =>
        HandleAsync(async () => TypedResults.Ok(MyWantedResponse.From(await command().ConfigureAwait(false))));

    private static Task<IResult> ModerationListAsync(WantedService wanted, AdminOptions options, CancellationToken cancellationToken) =>
        HandleAsync(async () => TypedResults.Ok(new WantedModerationListResponse(
            [.. (await wanted.ListPendingReviewAsync(cancellationToken, options.ModerationQueueLimit).ConfigureAwait(false)).Select(MyWantedResponse.From)], options.BulkLimit)));

    private static Task<IResult> ModerationSearchAsync(string? state, string? q, string? cursor, WantedService wanted, AdminOptions options, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            WantedState? only = null;
            if (!string.IsNullOrEmpty(state))
            {
                if (!EnumText.TryParse<WantedState>(state, out var parsed))
                {
                    return AdminEndpoints.Invalid("state", "state is a state of a Room Wanted ad.");
                }

                only = parsed;
            }

            var (query, problem) = AdSearchQuery.Parse(q, cursor);
            if (query is null)
            {
                return problem!;
            }

            var found = await wanted.SearchAsync(new WantedSearch(only, query.Text, query.Id, query.Before), options.QueuePageSize + 1, cancellationToken).ConfigureAwait(false);
            var page = found.Take(options.QueuePageSize).ToList();
            return TypedResults.Ok(new FoundWantedResponse(
                [.. page.Select(a => new WantedModerationResponse(a.OwnerId, MyWantedResponse.From(a.Ad)))], found.Count > page.Count ? page[^1].Ad.Ad.Id : null));
        });

    private static Task<IResult> ModerationGetAsync(Guid id, WantedService wanted, CancellationToken cancellationToken) =>
        HandleAsync(async () => await wanted.GetForModerationAsync(id, cancellationToken).ConfigureAwait(false) is { } view
            && await wanted.PosterOfAsync(id, cancellationToken).ConfigureAwait(false) is { } owner
            ? TypedResults.Ok(new WantedModerationResponse(owner, MyWantedResponse.From(view)))
            : NotFound());

    private static Task<IResult> DecideAsync(ICurrentUser user, HttpContext http, Func<AdminActor, Task> decide) =>
        HandleAsync(async () =>
        {
            await decide(AdminEndpoints.Actor(user, http)).ConfigureAwait(false);
            return TypedResults.NoContent();
        });

    /// <summary>A rejection or removal: the reason is checked first, the decision audited, and the poster told why.</summary>
    private static Task<IResult> DecideWithReasonAsync(
        Guid id, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, WantedService wanted, AdminService admin, ModerationNotices notices,
        string decision, string action, Func<Guid, Task> apply, CancellationToken cancellationToken) =>
        ModerationEndpoints.WithReasonAsync(body, (reason, note) => DecideAsync(user, http, actor =>
            ApplyWithReasonAsync(id, actor, reason, note, wanted, admin, notices, decision, action, apply, cancellationToken)));

    private static async Task ApplyWithReasonAsync(
        Guid id, AdminActor actor, ModerationReason reason, string? note, WantedService wanted, AdminService admin, ModerationNotices notices,
        string decision, string action, Func<Guid, Task> apply, CancellationToken cancellationToken)
    {
        var owner = await wanted.OwnerOfAsync(id, cancellationToken).ConfigureAwait(false) ?? throw new WantedDomainException("wanted.not_found", "Not found.");
        await apply(actor.Id).ConfigureAwait(false);
        await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, action, "wanted_request", id.ToString(), AdminCodes.Of(reason), note, actor.CorrelationId), cancellationToken).ConfigureAwait(false);
        await notices.SendAsync(owner, ReportSubjectKind.WantedRequest, id, decision, reason, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (WantedDomainException ex)
        {
            var status = ex.Code switch
            {
                "wanted.not_found" => StatusCodes.Status404NotFound,
                "wanted.own_ad" or "wanted.account_closing" => StatusCodes.Status403Forbidden,
                "wanted.invalid_state" or "wanted.concurrent_change" or "wanted.repost_cooldown" or "wanted.open_ads_limit" or "wanted.kind_locked" => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status422UnprocessableEntity,
            };
            return ProfileEndpoints.Problem(status, ex.Code, ex.Message);
        }
    }

    private static ProblemHttpResult NotFound() => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "wanted.not_found", "Ad not found.");

    private static ValidationProblem Invalid(Dictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "wanted.validation_failed" });

    private static string[] Split(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    internal static List<TEnum> ParseList<TEnum>(string? text, string field, Dictionary<string, string[]> errors)
        where TEnum : struct, Enum => ParseList<TEnum>(Split(text), field, errors);

    internal static List<TEnum> ParseList<TEnum>(IReadOnlyList<string>? values, string field, Dictionary<string, string[]> errors)
        where TEnum : struct, Enum
    {
        var result = new List<TEnum>();
        foreach (var value in values ?? [])
        {
            if (Wire.TryParse<TEnum>(value, out var parsed))
            {
                result.Add(parsed);
            }
            else
            {
                errors[field] = [$"One of: {string.Join(", ", Enum.GetValues<TEnum>().Select(Wire.Of))}."];
            }
        }

        return result;
    }

    /// <summary>An opaque cursor: the last item's freshness time and ID.</summary>
    private static string EncodeCursor(DateTimeOffset freshAt, Guid id) =>
        Convert.ToBase64String(Encoding.ASCII.GetBytes($"{freshAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}:{id:N}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static (DateTimeOffset? FreshAt, Guid? Id) DecodeCursor(string? cursor, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return (null, null);
        }

        try
        {
            if (cursor.Length <= 100)
            {
                var base64 = cursor.Replace('-', '+').Replace('_', '/');
                base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
                var parts = Encoding.ASCII.GetString(Convert.FromBase64String(base64)).Split(':');
                if (parts.Length == 2
                    && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                    && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
                    && Guid.TryParseExact(parts[1], "N", out var id))
                {
                    return (new DateTimeOffset(ticks, TimeSpan.Zero), id);
                }
            }
        }
        catch (FormatException)
        {
        }

        errors["cursor"] = ["Use the cursor of the previous page."];
        return (null, null);
    }

}
