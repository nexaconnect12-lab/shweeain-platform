using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Media;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Core.Api.Listings;

/// <summary>
/// My Ads (API_DESIGN.md §6.3, Phase 14): <c>/listings/v1/my-listings</c>. A valid token with <c>listing.manage</c>;
/// only the token subject's own listings exist here (others answer 404). Responses carry the decrypted unit number in the
/// edit document, so nothing is cached (<c>no-store</c>). Each listing lists the commands it allows now.
/// </summary>
internal static class MyListingEndpoints
{
    /// <summary>The document limit plus room for the envelope.</summary>
    private const int MaxBodyBytes = DraftDocuments.MaxBytes + 1024;

    public static IEndpointRouteBuilder MapMyListingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/listings/v1/my-listings").WithTags("Listings").RequirePermission(Permissions.ListingManage);
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        group.MapGet("/", ListAsync).WithName("ListMyListings");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetMyListing");
        group.MapPut("/{id:guid}", EditAsync).WithName("EditMyListing").RequireTerms().RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteMyListing").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/pause", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.PauseAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("PauseMyListing").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/resume", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.ResumeMineAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("ResumeMyListing").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/mark-rented", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.MarkRentedAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("MarkMyListingRented").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/confirm-availability", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.ConfirmMineAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("ConfirmMyListingAvailability").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/archive", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.ArchiveAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("ArchiveMyListing").RequireRateLimiting(DraftEndpoints.WritePolicy);
        group.MapPost("/{id:guid}/resubmit", (Guid id, ICurrentUser user, ListingService s, CancellationToken ct) =>
            CommandAsync(id, user, s, () => s.ResubmitMineAsync(ProfileEndpoints.UserId(user), id, ct), ct)).WithName("ResubmitMyListing").RequireTerms().RequireRateLimiting(DraftEndpoints.PublishPolicy);
        group.MapPost("/{id:guid}/repost", RepostAsync).WithName("RepostMyListing").RequireTerms().RequireRateLimiting(DraftEndpoints.PublishPolicy);
        group.MapGet("/{id:guid}/history", HistoryAsync).WithName("GetMyListingHistory");
        group.MapGet("/{id:guid}/stats", StatsAsync).WithName("GetMyListingStats");
        return app;
    }

    private static Task<IResult> ListAsync(ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var items = await listings.ListMineAsync(ProfileEndpoints.UserId(user), cancellationToken).ConfigureAwait(false);
            return Json(new MyListingListResponse([.. items.Select(MyListingResponse.From)]));
        });

    private static Task<IResult> GetAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () => await listings.GetMineAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } detail
            ? Json(MyListingDetailResponse.From(detail))
            : NotFound());

    /// <summary><c>{ "version": n, "data": {…wizard document…} }</c>; only the editable parts of the document are used.</summary>
    private static async Task<IResult> EditAsync(Guid id, HttpRequest request, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var body = await JsonBody.ReadObjectAsync(request, MaxBodyBytes, errors, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Invalid(errors);
        }

        long? version = null;
        string? data = null;
        foreach (var member in body.RootElement.EnumerateObject())
        {
            switch (member.Name)
            {
                case "version" when member.Value.ValueKind == JsonValueKind.Number && member.Value.TryGetInt64(out var v) && v >= 1:
                    version = v;
                    break;
                case "data" when member.Value.ValueKind == JsonValueKind.Object:
                    data = member.Value.GetRawText();
                    break;
                case "version" or "data":
                    errors[member.Name] = [member.Name == "data" ? "A JSON object." : "A positive integer."];
                    break;
                default:
                    errors[member.Name] = ["Unknown field."];
                    break;
            }
        }

        if (version is null)
        {
            errors.TryAdd("version", ["The version you last loaded is required."]);
        }

        if (data is null)
        {
            errors.TryAdd("data", ["The listing document is required."]);
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var document = DraftDocuments.Parse(data!, DraftEndpoints.StoredPhotos, out var documentErrors);
        if (document is null)
        {
            return Invalid(documentErrors);
        }

        return await HandleAsync(async () =>
        {
            var edited = await listings.EditMineAsync(ProfileEndpoints.UserId(user), id, version!.Value, document, cancellationToken).ConfigureAwait(false);
            return Json(new MyListingEditedResponse(MyListingDetailResponse.From(edited.Listing), edited.HeldForReview, [.. edited.ReviewReasons.Select(WireText.Of)]));
        }).ConfigureAwait(false);
    }

    private static Task<IResult> DeleteAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            await listings.DeleteMineAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false);
            return TypedResults.NoContent();
        });

    /// <summary>
    /// Repost (FR-LST-09): <c>{ "priceAmount": 750, "priceBasis": "per_room", "availableFrom": "2027-01-01" }</c>. The
    /// advertiser confirms both every time (INV-03); the currency is the country's.
    /// </summary>
    private static async Task<IResult> RepostAsync(Guid id, HttpRequest request, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        using var body = await JsonBody.ReadObjectAsync(request, 1024, errors, cancellationToken).ConfigureAwait(false);
        if (body is null)
        {
            return Invalid(errors);
        }

        RepostRequest? repost = null;
        try
        {
            repost = body.RootElement.Deserialize<RepostRequest>(DraftDocuments.Json);
        }
        catch (JsonException ex)
        {
            errors[string.IsNullOrEmpty(ex.Path) ? "body" : ex.Path.TrimStart('$', '.')] = ["Not valid here: unknown member, wrong type or unknown value."];
        }

        if (repost is not null)
        {
            if (repost.PriceAmount is not > 0)
            {
                errors["priceAmount"] = ["Confirm the monthly rent."];
            }

            if (repost.PriceBasis is null)
            {
                errors["priceBasis"] = ["Confirm what the rent covers."];
            }

            if (repost.AvailableFrom is null)
            {
                errors["availableFrom"] = ["Confirm the date it is available from."];
            }
        }

        if (repost is null || errors.Count > 0)
        {
            return Invalid(errors);
        }

        return await CommandAsync(id, user, listings, () => listings.RepostMineAsync(
            ProfileEndpoints.UserId(user), id, new RepostCommand(repost.PriceAmount!.Value, string.Empty, repost.PriceBasis!.Value, repost.AvailableFrom!.Value), cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private static Task<IResult> HistoryAsync(Guid id, ICurrentUser user, ListingService listings, CancellationToken cancellationToken) =>
        HandleAsync(async () => await listings.GetMyHistoryAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } items
            ? Json(new MyListingHistoryResponse([.. items.Select(i => new MyListingHistoryItemResponse(i.At, WireText.Of(i.Action), WireText.Of(i.StateAfter), i.Changes, i.PriceAmount))]))
            : NotFound());

    private static Task<IResult> StatsAsync(Guid id, int? days, ICurrentUser user, ListingService listings, CancellationToken cancellationToken)
    {
        if (days is < 1 or > ListingService.MaxStatsDays)
        {
            return Task.FromResult<IResult>(Invalid(new Dictionary<string, string[]> { ["days"] = [$"From 1 to {ListingService.MaxStatsDays}."] }));
        }

        return HandleAsync(async () => await listings.GetMyStatsAsync(ProfileEndpoints.UserId(user), id, days ?? ListingService.SummaryViewDays, cancellationToken).ConfigureAwait(false) is { } stats
            ? Json(new MyListingStatsResponse(stats.From, stats.To, stats.TotalViews, stats.TotalShares, [.. stats.Days.Select(d => new DailyStatResponse(d.Day, d.Views, d.Shares))]))
            : NotFound());
    }

    /// <summary>Runs a lifecycle command and answers with the listing's summary as it is now.</summary>
    private static Task<IResult> CommandAsync(Guid id, ICurrentUser user, ListingService listings, Func<Task> command, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            await command().ConfigureAwait(false);
            return await listings.GetMySummaryAsync(ProfileEndpoints.UserId(user), id, cancellationToken).ConfigureAwait(false) is { } summary
                ? Json(MyListingResponse.From(summary))
                : NotFound();
        });

    private static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (ListingDomainException ex) when (ex.Code == "listing.publish_blocked")
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: ex.Message,
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = ex.Code,
                    ["problems"] = ex.Violations.Select(v => new ProblemItem(v.Code, v.Message, null)).ToList(),
                });
        }
        catch (ListingDomainException ex)
        {
            return ex.Code switch
            {
                "listing.not_found" => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, ex.Code, ex.Message),
                "listing.advertiser_required" => ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, ex.Code, ex.Message),
                "listing.concurrent_change" or "listing.offer_already_live" or "listing.invalid_state" or "listing.repost_cooldown"
                    or "listing.offer_identity_locked" or "listing.expired"
                    => ProfileEndpoints.Problem(StatusCodes.Status409Conflict, ex.Code, ex.Message),
                _ => ProfileEndpoints.Problem(StatusCodes.Status400BadRequest, ex.Code, ex.Message),
            };
        }
    }

    private static ProblemHttpResult NotFound() => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found.");

    private static ValidationProblem Invalid(Dictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors, title: "The request is not valid.", extensions: new Dictionary<string, object?> { ["code"] = "listing.invalid_request" });

    /// <summary>Same JSON rules as drafts (snake_case enum values, nulls left out), since the edit document is a draft document.</summary>
    private static IResult Json<T>(T value) => Results.Json(value, DraftDocuments.Json);
}

internal sealed record RepostRequest(decimal? PriceAmount, PriceBasis? PriceBasis, DateOnly? AvailableFrom);

internal sealed record MyListingPriceResponse(decimal Amount, string Currency, string Basis);

internal sealed record MyListingResponse(
    Guid Id,
    long Number,
    long Version,
    string State,
    string? TitleMy,
    string? TitleEn,
    ListingPhotoResponse? Cover,
    MyListingPriceResponse Price,
    DateOnly AvailableFrom,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? ExpiresAt,
    bool ExpiresSoon,
    DateTimeOffset? RepostedAt,
    int RepostCount,
    DateTimeOffset? RepostAvailableAt,
    DateTimeOffset? AvailabilityConfirmedAt,
    IReadOnlyList<string> ReviewReasons,
    IReadOnlyList<string> Commands,
    int Views30Days,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? AnswerBy,
    bool PausedWithoutAnswer)
{
    public static MyListingResponse From(MyListingSummary s) => new(
        s.Id,
        s.Number,
        s.Version,
        WireText.Of(s.State),
        s.TitleMy,
        s.TitleEn,
        s.CoverPhotoId is { } cover ? new ListingPhotoResponse(cover, MediaEndpoints.Urls(cover)) : null,
        new MyListingPriceResponse(s.PriceAmount, s.Currency, WireText.Of(s.PriceBasis)),
        s.AvailableFrom,
        s.PublishedAt,
        s.ExpiresAt,
        s.ExpiresSoon,
        s.RepostedAt,
        s.RepostCount,
        s.RepostAvailableAt,
        s.AvailabilityConfirmedAt,
        [.. s.ReviewReasons.Select(WireText.Of)],
        [.. s.Commands.Select(WireText.Of)],
        s.Views,
        s.UpdatedAt,
        s.AnswerBy,
        s.PausedWithoutAnswer);
}

internal sealed record MyListingListResponse(IReadOnlyList<MyListingResponse> Items);

/// <summary>The summary plus the wizard document to edit (address, property and rooms are read-only once published).</summary>
internal sealed record MyListingDetailResponse(MyListingResponse Listing, DraftDocument Data)
{
    public static MyListingDetailResponse From(MyListingDetail d) => new(MyListingResponse.From(d.Summary), d.Document);
}

internal sealed record MyListingEditedResponse(MyListingDetailResponse Listing, bool HeldForReview, IReadOnlyList<string> ReviewReasons);

internal sealed record MyListingHistoryItemResponse(DateTimeOffset At, string Action, string StateAfter, IReadOnlyList<string> Changes, decimal? PriceAmount);

internal sealed record MyListingHistoryResponse(IReadOnlyList<MyListingHistoryItemResponse> Items);

internal sealed record DailyStatResponse(DateOnly Day, int Views, int Shares);

internal sealed record MyListingStatsResponse(DateOnly From, DateOnly To, int TotalViews, int TotalShares, IReadOnlyList<DailyStatResponse> Days);
