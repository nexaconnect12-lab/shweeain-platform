using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Admin;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;

namespace ShweEain.Core.Api.Listings;

/// <summary>
/// Listing moderation in the admin API (Phase 20, ADR-0018; it replaced the Phase 13 <c>/moderation/v1</c> API, K-98,
/// K-102): the review queue, any listing as moderators see it, and approve, reject, remove or remove one photo. Each
/// decision is written to the audit log; rejections and removals notify the advertiser with the reason.
/// </summary>
internal static partial class ModerationEndpoints
{
    public static IEndpointRouteBuilder MapModerationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAdminGroup("/listings", "Moderation");
        group.MapGet("/", SearchAsync).RequirePermission(Permissions.ListingModerate).WithName("SearchListingsForModeration");
        group.MapGet("/review", ListAsync).RequirePermission(Permissions.ListingModerate).WithName("ListListingsInReview");
        group.MapGet("/{id:guid}", GetAsync).RequirePermission(Permissions.ReportsView).WithName("GetListingForModeration");
        group.MapPost("/{id:guid}/approve", ApproveAsync).RequirePermission(Permissions.ListingModerate).WithName("ApproveListing");
        group.MapPost("/{id:guid}/reject", RejectAsync).RequirePermission(Permissions.ListingModerate).WithName("RejectListing")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        group.MapPost("/reject", RejectSeveralAsync).RequirePermission(Permissions.ListingModerate).WithName("RejectListings")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        group.MapPost("/{id:guid}/remove", RemoveAsync).RequirePermission(Permissions.ListingModerate).WithName("RemoveListing")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        group.MapPost("/{id:guid}/photos/{photoId:guid}/remove", RemovePhotoAsync).RequirePermission(Permissions.ListingModerate).WithName("RemoveListingPhoto")
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        return app;
    }

    private static async Task<IResult> ListAsync(ListingModerationService moderation, AdminOptions options, CancellationToken cancellationToken)
    {
        var items = await moderation.ListPendingReviewAsync(options.ModerationQueueLimit, cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new ModerationListResponse([.. items.Select(i => new ModerationItemResponse(i.ListingId, new TextResponse(i.TitleMy, i.TitleEn), [.. i.ReviewReasons.Select(WireText.Of)], i.SubmittedAt))], options.BulkLimit));
    }

    private static async Task<IResult> SearchAsync(string? state, string? q, string? cursor, ListingModerationService moderation, AdminOptions options, CancellationToken cancellationToken)
    {
        ListingState? wanted = null;
        if (!string.IsNullOrEmpty(state))
        {
            if (!EnumText.TryParse<ListingState>(state, out var parsed) || parsed == ListingState.Draft)
            {
                return AdminEndpoints.Invalid("state", "state is a listing state other than draft.");
            }

            wanted = parsed;
        }

        var (query, problem) = AdSearchQuery.Parse(q, cursor);
        if (query is null)
        {
            return problem!;
        }

        var found = await moderation.SearchAsync(new AdSearch(wanted, query.Text, query.Id, query.Before), options.QueuePageSize + 1, cancellationToken).ConfigureAwait(false);
        var page = found.Take(options.QueuePageSize).ToList();
        return TypedResults.Ok(new FoundListingsResponse(
            [.. page.Select(l => new FoundListingResponse(l.ListingId, new TextResponse(l.TitleMy, l.TitleEn), WireText.Of(l.State), l.AdvertiserId, l.CreatedAt, l.PublishedAt, l.ExpiresAt))],
            found.Count > page.Count ? page[^1].ListingId : null));
    }

    private static async Task<IResult> GetAsync(Guid id, ListingModerationService moderation, CancellationToken cancellationToken) =>
        await moderation.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } view
            ? TypedResults.Ok(new ModerationResponse(WireText.Of(view.State), [.. view.ReviewReasons.Select(WireText.Of)], view.AdvertiserId, PublicListingResponse.From(view.Listing)))
            : ProfileEndpoints.Problem(StatusCodes.Status404NotFound, "listing.not_found", "Listing not found.");

    private static Task<IResult> ApproveAsync(Guid id, ICurrentUser user, HttpContext http, ListingModerationService moderation, AdminService admin, CancellationToken cancellationToken) =>
        AdminEndpoints.HandleAsync(() => DecideAsync(async actor =>
        {
            await moderation.ApproveWithCurrentStandingAsync(id, actor.Id, cancellationToken).ConfigureAwait(false);
            await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.ListingApproved, "listing", id.ToString(), CorrelationId: actor.CorrelationId), cancellationToken).ConfigureAwait(false);
        }, user, http));

    private static Task<IResult> RejectAsync(
        Guid id, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, ListingModerationService moderation, AdminService admin, ModerationNotices notices, CancellationToken cancellationToken) =>
        WithReasonAsync(body, (reason, note) => DecideAsync(actor => RejectOneAsync(id, actor, reason, note, moderation, admin, notices, cancellationToken), user, http));

    private static Task<IResult> RejectSeveralAsync(BulkRejectRequest body, ICurrentUser user, HttpContext http, BulkRejection bulk, CancellationToken cancellationToken) =>
        bulk.RunAsync(body, user, http, (services, id, actor, reason, note, ct) => RejectOneAsync(
            id, actor, reason, note, services.GetRequiredService<ListingModerationService>(), services.GetRequiredService<AdminService>(), services.GetRequiredService<ModerationNotices>(), ct), cancellationToken);

    private static async Task RejectOneAsync(
        Guid id, AdminActor actor, ModerationReason reason, string? note, ListingModerationService moderation, AdminService admin, ModerationNotices notices, CancellationToken cancellationToken)
    {
        var advertiser = await AdvertiserAsync(moderation, id, cancellationToken).ConfigureAwait(false);
        await moderation.RejectAsync(id, actor.Id, cancellationToken).ConfigureAwait(false);
        await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.ListingRejected, "listing", id.ToString(), AdminCodes.Of(reason), note, actor.CorrelationId), cancellationToken).ConfigureAwait(false);
        await notices.SendAsync(advertiser, ReportSubjectKind.Listing, id, "rejected", reason, cancellationToken).ConfigureAwait(false);
    }

    private static Task<IResult> RemoveAsync(
        Guid id, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, ListingModerationService moderation, AdminService admin, ModerationNotices notices, CancellationToken cancellationToken) =>
        WithReasonAsync(body, (reason, note) => DecideAsync(async actor =>
        {
            var advertiser = await AdvertiserAsync(moderation, id, cancellationToken).ConfigureAwait(false);
            await moderation.RemoveAsync(id, actor.Id, AdminCodes.Of(reason), cancellationToken).ConfigureAwait(false);
            await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.ListingRemoved, "listing", id.ToString(), AdminCodes.Of(reason), note, actor.CorrelationId), cancellationToken).ConfigureAwait(false);
            await notices.SendAsync(advertiser, ReportSubjectKind.Listing, id, "removed", reason, cancellationToken).ConfigureAwait(false);
        }, user, http));

    /// <summary>The ad stays online. The audit entry names the photo, because the ad no longer does.</summary>
    private static Task<IResult> RemovePhotoAsync(
        Guid id, Guid photoId, ModerationDecisionRequest body, ICurrentUser user, HttpContext http, ListingModerationService moderation, AdminService admin, ModerationNotices notices, CancellationToken cancellationToken) =>
        WithReasonAsync(body, (reason, note) => DecideAsync(async actor =>
        {
            var advertiser = await AdvertiserAsync(moderation, id, cancellationToken).ConfigureAwait(false);
            await moderation.RemovePhotoAsync(id, photoId, actor.Id, cancellationToken).ConfigureAwait(false);
            var details = note is null ? $"photo {photoId}" : $"photo {photoId}: {note}";
            await admin.AuditAsync(new AuditRecord(actor.Id, actor.Roles, AuditActions.ListingPhotoRemoved, "listing", id.ToString(), AdminCodes.Of(reason), details, actor.CorrelationId), cancellationToken).ConfigureAwait(false);
            await notices.SendAsync(advertiser, ReportSubjectKind.Listing, id, "photo_removed", reason, cancellationToken).ConfigureAwait(false);
        }, user, http));

    private static async Task<Guid> AdvertiserAsync(ListingModerationService moderation, Guid id, CancellationToken cancellationToken) =>
        (await moderation.GetAsync(id, cancellationToken).ConfigureAwait(false))?.AdvertiserId
        ?? throw new ListingDomainException("listing.not_found", "Listing not found.");

    /// <summary>Checks the reason code and the note before anything changes, then runs the decision.</summary>
    internal static Task<IResult> WithReasonAsync(ModerationDecisionRequest body, Func<ModerationReason, string?, Task<IResult>> decide)
    {
        ArgumentNullException.ThrowIfNull(body);
        return AdminEndpoints.HandleAsync(async () =>
        {
            if (AdminCodes.Parse<ModerationReason>(body.Reason) is not { } reason)
            {
                return AdminEndpoints.Invalid("reason", "reason is misleading, prohibited, duplicate, discriminatory, scam, poor_quality, already_rented or other.");
            }

            var note = FreeText.Clean(body.Note, ReportCase.MaxNoteLength, "admin.note");
            return await decide(reason, note).ConfigureAwait(false);
        });
    }

    private static async Task<IResult> DecideAsync(Func<AdminActor, Task> decide, ICurrentUser user, HttpContext http)
    {
        try
        {
            await decide(AdminEndpoints.Actor(user, http)).ConfigureAwait(false);
            return TypedResults.NoContent();
        }
        catch (ListingDomainException ex)
        {
            return ex.Code switch
            {
                "listing.not_found" or "listing.photo_not_found" => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, ex.Code, ex.Message),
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

internal sealed record ModerationItemResponse(Guid ListingId, TextResponse Title, IReadOnlyList<string> ReviewReasons, DateTimeOffset SubmittedAt);

/// <summary><c>BulkLimit</c>: how many of them can be rejected together.</summary>
internal sealed record ModerationListResponse(IReadOnlyList<ModerationItemResponse> Items, int BulkLimit);

internal sealed record FoundListingResponse(
    Guid ListingId, TextResponse Title, string State, Guid AdvertiserId, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, DateTimeOffset? ExpiresAt);

internal sealed record FoundListingsResponse(IReadOnlyList<FoundListingResponse> Items, Guid? NextCursor);

internal sealed record ModerationResponse(string State, IReadOnlyList<string> ReviewReasons, Guid AdvertiserId, PublicListingResponse Listing);
