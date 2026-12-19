using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Core.Api.Listings;

/// <summary>
/// Minimal moderation API (Phase 13, owner decision: flagged listings are held until approved). Needs
/// <c>listing.moderate</c> (realm role <c>moderator</c>). The portal, moderator audit log and removal reasons come with
/// Phase 20 (K-98). Until then every decision is written to the log with the moderator's ID.
/// </summary>
internal static partial class ModerationEndpoints
{
    public static IEndpointRouteBuilder MapModerationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/moderation/v1/listings").WithTags("Moderation").RequirePermission(Permissions.ListingModerate);
        group.MapGet("/", ListAsync).WithName("ListListingsInReview");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetListingForModeration");
        group.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApproveListing");
        group.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectListing");
        return app;
    }

    private static async Task<IResult> ListAsync(ListingModerationService moderation, CancellationToken cancellationToken)
    {
        var items = await moderation.ListPendingReviewAsync(100, cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new ModerationListResponse([.. items.Select(i => new ModerationItemResponse(i.ListingId, new TextResponse(i.TitleMy, i.TitleEn), [.. i.ReviewReasons.Select(WireText.Of)], i.SubmittedAt))]));
    }

    private static async Task<IResult> GetAsync(Guid id, ListingModerationService moderation, CancellationToken cancellationToken) =>
        await moderation.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } view
            ? TypedResults.Ok(new ModerationResponse(WireText.Of(view.State), [.. view.ReviewReasons.Select(WireText.Of)], PublicListingResponse.From(view.Listing)))
            : ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found.");

    private static Task<IResult> ApproveAsync(Guid id, ICurrentUser user, ListingModerationService moderation, ILoggerFactory logs, CancellationToken cancellationToken) =>
        HandleAsync("approve", id, user, logs, moderator => moderation.ApproveWithCurrentStandingAsync(id, moderator, cancellationToken));

    private static Task<IResult> RejectAsync(Guid id, ICurrentUser user, ListingModerationService moderation, ILoggerFactory logs, CancellationToken cancellationToken) =>
        HandleAsync("reject", id, user, logs, moderator => moderation.RejectAsync(id, moderator, cancellationToken));

    private static async Task<IResult> HandleAsync(string decision, Guid listingId, ICurrentUser user, ILoggerFactory logs, Func<Guid, Task> action)
    {
        var moderator = ProfileEndpoints.UserId(user);
        var log = logs.CreateLogger("ShweEain.Moderation");
        try
        {
            await action(moderator).ConfigureAwait(false);
            LogDecision(log, decision, listingId, moderator);
            return TypedResults.NoContent();
        }
        catch (ListingDomainException ex)
        {
            return ex.Code switch
            {
                "listing.not_found" => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, ex.Code, ex.Message),
                "listing.own_listing" => ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, ex.Code, ex.Message),
                "listing.invalid_state" or "listing.concurrent_change" or "listing.offer_already_live" => ProfileEndpoints.Problem(StatusCodes.Status409Conflict, ex.Code, ex.Message),
                _ => TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: ex.Message, extensions: new Dictionary<string, object?>
                {
                    ["code"] = ex.Code,
                    ["problems"] = ex.Violations.Select(v => new { v.Code, v.Message }).ToList(),
                }),
            };
        }
    }
}

internal static partial class ModerationEndpoints
{
    [LoggerMessage(EventId = 1301, Level = LogLevel.Information, Message = "Moderation decision {Decision} on listing {ListingId} by moderator {ModeratorId}.")]
    private static partial void LogDecision(ILogger logger, string decision, Guid listingId, Guid moderatorId);
}

internal sealed record ModerationItemResponse(Guid ListingId, TextResponse Title, IReadOnlyList<string> ReviewReasons, DateTimeOffset SubmittedAt);

internal sealed record ModerationListResponse(IReadOnlyList<ModerationItemResponse> Items);

internal sealed record ModerationResponse(string State, IReadOnlyList<string> ReviewReasons, PublicListingResponse Listing);
