using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Core.Api.Wanted;
using ShweEain.Listing.Application;
using ShweEain.Listing.Domain;
using ShweEain.Wanted.Application;
using ShweEain.Wanted.Domain;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// Appeals (ADR-0025): members ask for a review of their own removed ad (<c>/appeals/v1</c>, through the gateway); staff
/// see the list, record an appeal a suspended person sent by e-mail, and decide (<c>/admin/v1/appeals</c>).
/// </summary>
internal static class AppealEndpoints
{
    /// <summary>1,000 characters of Myanmar text, which JSON may escape to 6 bytes each.</summary>
    private const int MaxBodyBytes = 16 * 1024;

    public static IEndpointRouteBuilder MapAppealEndpoints(this IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/appeals/v1").WithTags("Appeals").RequirePermission(Permissions.ReportsFile);
        mine.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context).ConfigureAwait(false);
        });
        MapMine(mine, "/listings/{id:guid}", AppealSubjectKind.Listing, "Listing");
        MapMine(mine, "/wanted/{id:guid}", AppealSubjectKind.WantedRequest, "WantedRequest");

        var staff = app.MapAdminGroup("/appeals", "Appeals");
        staff.MapGet("/", ListAsync).RequirePermission(Permissions.ReportsView).WithName("ListAppeals");
        staff.MapGet("/{id:guid}", GetAsync).RequirePermission(Permissions.ReportsView).WithName("GetAppeal");
        staff.MapPost("/{id:guid}/accept", (Guid id, AppealDecisionRequest body, ICurrentUser user, HttpContext http, AppealService appeals, ModerationNotices notices, TimeProvider clock, CancellationToken ct) =>
            DecideAsync(id, true, body, user, http, appeals, notices, clock, ct)).RequirePermission(Permissions.ReportsHandle).WithName("AcceptAppeal").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        staff.MapPost("/{id:guid}/decline", (Guid id, AppealDecisionRequest body, ICurrentUser user, HttpContext http, AppealService appeals, ModerationNotices notices, TimeProvider clock, CancellationToken ct) =>
            DecideAsync(id, false, body, user, http, appeals, notices, clock, ct)).RequirePermission(Permissions.ReportsHandle).WithName("DeclineAppeal").WithMetadata(new RequestSizeLimitAttribute(AdminEndpoints.MaxBodyBytes));
        app.MapAdminGroup("/users/{id:guid}/appeals", "Appeals")
            .MapPost("/", RecordAsync).RequirePermission(Permissions.ReportsHandle).WithName("RecordSuspensionAppeal").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        return app;
    }

    private static void MapMine(RouteGroupBuilder group, string path, AppealSubjectKind kind, string name)
    {
        group.MapGet(path, (Guid id, ICurrentUser user, AppealService appeals, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            await appeals.GetStateAsync(ProfileEndpoints.UserId(user), kind, id, ct).ConfigureAwait(false) is { } state
                ? TypedResults.Ok(AppealStateResponse.From(state))
                : AdminEndpoints.NotFound("appeal.subject_not_found", "This ad was not removed.")))
            .RequireRateLimiting(WantedEndpoints.ReadPolicy).WithName($"Get{name}Appeal");
        group.MapPost(path, (Guid id, AppealRequest body, ICurrentUser user, AppealService appeals, CancellationToken ct) => AdminEndpoints.HandleAsync(async () =>
            TypedResults.Created($"/appeals/v1{path.Replace("{id:guid}", id.ToString(), StringComparison.Ordinal)}",
                AppealStateResponse.From(await appeals.FileAsync(ProfileEndpoints.UserId(user), kind, id, body.Explanation, ct).ConfigureAwait(false)))))
            .RequireRateLimiting(AdminEndpoints.ReportPolicy).WithName($"Appeal{name}Removal").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
    }

    private static Task<IResult> ListAsync(AppealService appeals, TimeProvider clock, string? status, string? cursor, CancellationToken cancellationToken) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            if ((status is null ? AppealStatus.Open : AdminCodes.Parse<AppealStatus>(status)) is not { } parsed)
            {
                return AdminEndpoints.Invalid("status", "status is open, accepted, declined or closed.");
            }

            var page = await appeals.ListAsync(parsed, cursor, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return TypedResults.Ok(new AppealPageResponse([.. page.Items.Select(a => AppealSummaryResponse.From(a, now))], page.NextCursor));
        });

    private static Task<IResult> GetAsync(Guid id, ICurrentUser user, AppealService appeals, TimeProvider clock, CancellationToken cancellationToken) =>
        AdminEndpoints.HandleAsync(async () =>
            await appeals.GetAsync(id, cancellationToken).ConfigureAwait(false) is { } appeal
                ? TypedResults.Ok(AppealResponse.From(appeal, user, clock.GetUtcNow()))
                : AdminEndpoints.NotFound("appeal.not_found", "Appeal not found."));

    private static Task<IResult> DecideAsync(
        Guid id, bool accept, AppealDecisionRequest body, ICurrentUser user, HttpContext http, AppealService appeals, ModerationNotices notices, TimeProvider clock, CancellationToken cancellationToken) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            if (await appeals.DecideAsync(AdminEndpoints.Actor(user, http), id, accept, body.Note, kind => user.Has(PermissionFor(kind)), cancellationToken).ConfigureAwait(false) is not { } decided)
            {
                return AdminEndpoints.NotFound("appeal.not_found", "Appeal not found.");
            }

            // A suspended person cannot sign in, so staff answer their e-mail; the owner of an ad reads it in the app.
            if (decided is { SubjectKind: not AppealSubjectKind.Suspension, Status: AppealStatus.Accepted or AppealStatus.Declined })
            {
                await notices.SendAsync(
                    decided.UserId,
                    decided.SubjectKind == AppealSubjectKind.Listing ? ReportSubjectKind.Listing : ReportSubjectKind.WantedRequest,
                    decided.SubjectId,
                    decided.Status == AppealStatus.Accepted ? "restored" : "appeal_declined",
                    AdminCodes.Parse<ModerationReason>(decided.DecisionReason) ?? ModerationReason.Other,
                    cancellationToken).ConfigureAwait(false);
            }

            return TypedResults.Ok(AppealResponse.From(decided, user, clock.GetUtcNow()));
        });

    private static Task<IResult> RecordAsync(
        Guid id, RecordAppealRequest body, ICurrentUser user, HttpContext http, AppealService appeals, ListingOptions listing, TimeProvider clock, CancellationToken cancellationToken) =>
        AdminEndpoints.HandleAsync(async () =>
        {
            if (!DateOnly.TryParseExact(body.ReceivedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day == DateOnly.MaxValue)
            {
                return AdminEndpoints.Invalid("receivedOn", "receivedOn is the date the e-mail arrived, yyyy-MM-dd.");
            }

            var zone = TimeZoneInfo.FindSystemTimeZoneById(listing.StatsTimeZone);
            var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone));
            var next = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue), zone));
            var appeal = await appeals.RecordForSuspensionAsync(AdminEndpoints.Actor(user, http), id, body.Explanation, start, next, cancellationToken).ConfigureAwait(false);
            return TypedResults.Created($"/admin/v1/appeals/{appeal.Id}", AppealResponse.From(appeal, user, clock.GetUtcNow()));
        });

    /// <summary>Taking a decision back needs the permission to make it.</summary>
    internal static string PermissionFor(AppealSubjectKind kind) => kind switch
    {
        AppealSubjectKind.Listing => Permissions.ListingModerate,
        AppealSubjectKind.WantedRequest => Permissions.WantedModerate,
        _ => Permissions.UsersSuspend,
    };
}

/// <summary>Listing and Wanted → Admin: removed ads and bringing them back (ADR-0025).</summary>
internal sealed class AppealSubjects(ListingModerationService listings, WantedService wanted) : IAppealSubjects
{
    public Task<Guid?> FindRemovedOwnerAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken) => kind switch
    {
        AppealSubjectKind.Listing => listings.FindRemovedAdvertiserAsync(subjectId, cancellationToken),
        AppealSubjectKind.WantedRequest => wanted.FindRemovedOwnerAsync(subjectId, cancellationToken),
        _ => Task.FromResult<Guid?>(null),
    };

    public async Task<bool> RestoreAsync(AppealSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        try
        {
            return kind switch
            {
                AppealSubjectKind.Listing => await listings.RestoreAsync(subjectId, cancellationToken).ConfigureAwait(false),
                AppealSubjectKind.WantedRequest => await wanted.RestoreAsync(subjectId, cancellationToken).ConfigureAwait(false),
                _ => false,
            };
        }
        catch (Exception ex) when (ex is ListingDomainException or WantedDomainException)
        {
            throw new AdminDomainException("admin.conflict", "The ad was changed at the same time; try again.");
        }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AppealRequest(string? Explanation);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AppealDecisionRequest(string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RecordAppealRequest(string? Explanation, string? ReceivedOn);

/// <summary>What the owner of a removed ad sees. <c>Status</c> is null when there is no appeal; never who decided, nor a note.</summary>
internal sealed record AppealStateResponse(string? Reason, DateTimeOffset? RemovedAt, DateTimeOffset? AppealUntil, bool CanAppeal, string? Status, DateTimeOffset? AppealedAt, DateTimeOffset? DecidedAt)
{
    public static AppealStateResponse From(AppealState s) => new(
        s.Reason, s.DecidedAt, s.AppealUntil, s.CanAppeal, s.Appeal is { } a ? AdminCodes.Of(a.Status) : null, s.Appeal?.CreatedAt, s.Appeal?.ClosedAt);
}

internal sealed record AppealSummaryResponse(
    Guid Id, string SubjectKind, Guid SubjectId, Guid UserId, string? DecisionReason, DateTimeOffset DecisionAt, string Channel, DateTimeOffset CreatedAt, DateTimeOffset DueAt, bool Overdue, string Status, DateTimeOffset? ClosedAt)
{
    public static AppealSummaryResponse From(Appeal a, DateTimeOffset now) => new(
        a.Id, AdminCodes.Of(a.SubjectKind), a.SubjectId, a.UserId, a.DecisionReason, a.DecisionAt, AdminCodes.Of(a.Channel), a.CreatedAt, a.DueAt, a.IsOverdue(now), AdminCodes.Of(a.Status), a.ClosedAt);
}

internal sealed record AppealPageResponse(IReadOnlyList<AppealSummaryResponse> Items, string? NextCursor);

/// <summary><c>Blocked</c> says why the reader may not decide an open appeal: <c>permission</c>, <c>same_decider</c> or <c>own</c>.</summary>
internal sealed record AppealResponse(AppealSummaryResponse Appeal, string? Explanation, Guid DecisionBy, Guid? RecordedBy, Guid? ClosedBy, string? Note, string? Blocked)
{
    public static AppealResponse From(Appeal a, ICurrentUser user, DateTimeOffset now)
    {
        var id = ProfileEndpoints.UserId(user);
        var blocked = a.Status != AppealStatus.Open ? null
            : !user.Has(Permissions.ReportsHandle) || !user.Has(AppealEndpoints.PermissionFor(a.SubjectKind)) ? "permission"
            : a.MayDecide(id) ? null
            : id == a.UserId ? "own" : "same_decider";
        return new(AppealSummaryResponse.From(a, now), a.Explanation, a.DecisionBy, a.RecordedBy, a.ClosedBy, a.Note, blocked);
    }
}
