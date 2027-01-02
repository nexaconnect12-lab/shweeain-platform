using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ShweEain.Admin.Application;
using ShweEain.Admin.Domain;
using ShweEain.BuildingBlocks.Hosting;
using ShweEain.BuildingBlocks.Hosting.Security;
using ShweEain.BuildingBlocks.Infrastructure.Persistence;
using ShweEain.Core.Api.Listings;
using ShweEain.Core.Api.Profile;
using ShweEain.Listing.Application;
using ShweEain.Messaging.Application;
using ShweEain.Profile.Application;
using ShweEain.Wanted.Application;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// The admin API for the admin portal (Phase 20, API_DESIGN §16, ADR-0018): dashboard, report queue and cases, account
/// look-up and suspension, and the audit log. Administrative roles count only on tokens issued to the admin client after
/// multi-factor sign-in (<see cref="AdminAuthOptions"/>), and the public gateway does not route <c>/admin</c>. Every
/// response is <c>no-store</c>; requests are limited per administrator.
/// </summary>
internal static partial class AdminEndpoints
{
    public const string AdminPolicy = "admin";
    public const string ReportPolicy = "reports-write";
    public const string VerifyPolicy = "admin-verify";

    /// <summary>A decision body is a reason code and a short note.</summary>
    internal const int MaxBodyBytes = 8 * 1024;

    public static WebApplicationBuilder AddAdminRateLimits(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(AdminPolicy, c => DraftEndpoints.PerUser(c, "ad", Options(c).RequestsPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(ReportPolicy, c => DraftEndpoints.PerUser(c, "rp", Options(c).ReportWritesPerMinute, TimeSpan.FromMinutes(1)));
            limiter.AddPolicy(VerifyPolicy, c => DraftEndpoints.PerUser(c, "av", Options(c).AuditVerifiesPerMinute, TimeSpan.FromMinutes(1)));
        });
        return builder;
    }

    private static AdminOptions Options(HttpContext context) => context.RequestServices.GetRequiredService<AdminOptions>();

    /// <summary>
    /// The <c>/admin/v1</c> group: no caching, per-administrator limits; each endpoint names its permission. An
    /// administrator whose own account is suspended is refused at once, without waiting for the token to lapse.
    /// </summary>
    public static RouteGroupBuilder MapAdminGroup(this IEndpointRouteBuilder app, string prefix, string tag)
    {
        var group = app.MapGroup("/admin/v1" + prefix).WithTags(tag).RequireRateLimiting(AdminPolicy);
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            if (http.RequestServices.GetRequiredService<ICurrentUser>() is { Id: { } actorId }
                && await http.RequestServices.GetRequiredService<AdminService>().IsSuspendedAsync(actorId, http.RequestAborted).ConfigureAwait(false))
            {
                return ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, "admin.actor_suspended", "Your account is suspended.");
            }

            return await next(context).ConfigureAwait(false);
        });
        return group;
    }

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapAdminGroup(string.Empty, "Admin");
        group.MapGet("/me", Me).RequirePermission(Permissions.AdminAccess).WithName("GetAdminMe");
        group.MapGet("/dashboard", DashboardAsync).RequirePermission(Permissions.AdminAccess).WithName("GetAdminDashboard");
        group.MapGet("/reports", ListCasesAsync).RequirePermission(Permissions.ReportsView).WithName("ListReportCases");
        group.MapGet("/reports/{id:guid}", GetCaseAsync).RequirePermission(Permissions.ReportsView).WithName("GetReportCase");
        group.MapPost("/reports/{id:guid}/resolve", ResolveAsync).RequirePermission(Permissions.ReportsHandle).WithName("ResolveReportCase")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/reports/{id:guid}/dismiss", DismissAsync).RequirePermission(Permissions.ReportsHandle).WithName("DismissReportCase")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapGet("/users/{id:guid}", GetUserAsync).RequirePermission(Permissions.UsersView).WithName("GetAdminUser");
        group.MapPost("/users/{id:guid}/suspend", SuspendAsync).RequirePermission(Permissions.UsersSuspend).WithName("SuspendUser")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapPost("/users/{id:guid}/unsuspend", UnsuspendAsync).RequirePermission(Permissions.UsersSuspend).WithName("UnsuspendUser")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        group.MapGet("/audit", ListAuditAsync).RequirePermission(Permissions.AuditView).WithName("ListAuditLog");
        group.MapPost("/audit/verify", VerifyAuditAsync).RequirePermission(Permissions.AuditView).RequireRateLimiting(VerifyPolicy).WithName("VerifyAuditLog");

        // Members report listings and requests from the apps (through the public gateway).
        var reports = app.MapGroup("/reports/v1").WithTags("Reports").RequirePermission(Permissions.ReportsFile).RequireRateLimiting(ReportPolicy);
        reports.MapPost("/listings/{id:guid}", (Guid id, ReportRequest body, ICurrentUser user, AdminService admin, CancellationToken ct) =>
            FileReportAsync(ReportSubjectKind.Listing, id, body, user, admin, ct)).WithName("ReportListing").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        reports.MapPost("/wanted/{id:guid}", (Guid id, ReportRequest body, ICurrentUser user, AdminService admin, CancellationToken ct) =>
            FileReportAsync(ReportSubjectKind.WantedRequest, id, body, user, admin, ct)).WithName("ReportWantedRequest").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        return app;
    }

    /// <summary>The acting administrator for the audit log.</summary>
    public static AdminActor Actor(ICurrentUser user, HttpContext http) => new(ProfileEndpoints.UserId(user), user.Roles, CorrelationId.Get(http));

    private static Ok<AdminMeResponse> Me(ICurrentUser user) =>
        TypedResults.Ok(new AdminMeResponse(ProfileEndpoints.UserId(user), [.. user.Roles.Order(StringComparer.Ordinal)], [.. Permissions.All.Where(user.Has).Order(StringComparer.Ordinal)]));

    private static async Task<IResult> DashboardAsync(AdminService admin, AppealService appeals, FeedbackService feedback, AdminOptions options, ListingModerationService listings, WantedService wanted, CancellationToken cancellationToken)
    {
        var pendingListings = await listings.ListPendingReviewAsync(options.PendingCountLimit, cancellationToken).ConfigureAwait(false);
        var pendingWanted = await wanted.ListPendingReviewAsync(cancellationToken, options.PendingCountLimit).ConfigureAwait(false);
        var cases = await admin.CountOpenCasesAsync(cancellationToken).ConfigureAwait(false);
        var suspended = await admin.CountActiveSuspensionsAsync(cancellationToken).ConfigureAwait(false);
        var openAppeals = await appeals.CountOpenAsync(cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new AdminDashboardResponse(
            pendingListings.Count, pendingWanted.Count, options.PendingCountLimit, cases.Open, cases.Urgent, cases.Overdue, suspended, openAppeals.Open, openAppeals.Overdue,
            await feedback.CountNewAsync(cancellationToken).ConfigureAwait(false)));
    }

    private static Task<IResult> ListCasesAsync(AdminService admin, TimeProvider clock, string? status, string? kind, string? cursor, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var parsedStatus = status is null ? CaseStatus.Open : AdminCodes.Parse<CaseStatus>(status);
            ReportSubjectKind? parsedKind = kind is null ? null : AdminCodes.Parse<ReportSubjectKind>(kind);
            if (parsedStatus is null || (kind is not null && parsedKind is null))
            {
                return Invalid("status", "status is open, resolved or dismissed; kind is listing, wanted_request or conversation.");
            }

            var page = await admin.ListCasesAsync(parsedStatus.Value, parsedKind, cursor, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return TypedResults.Ok(new CasePageResponse([.. page.Items.Select(c => CaseResponse.From(c, now))], page.NextCursor));
        });

    private static Task<IResult> GetCaseAsync(Guid id, ICurrentUser user, HttpContext http, AdminService admin, MessagingService messaging, TimeProvider clock, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (await admin.GetCaseAsync(Actor(user, http), id, cancellationToken).ConfigureAwait(false) is not { } detail)
            {
                return NotFound("admin.case_not_found", "Case not found.");
            }

            // Conversation reports keep their evidence in Messaging (ADR-0017); it is read only for this view.
            var sources = detail.Reports.Where(r => r.SourceReportId is not null).Select(r => r.SourceReportId!.Value).ToList();
            var evidence = (await messaging.ReportsAsync(sources, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id);
            return TypedResults.Ok(new CaseDetailResponse(
                CaseResponse.From(detail.Case, clock.GetUtcNow()),
                [.. detail.Reports.Select(r => ReportResponse.From(r, r.SourceReportId is { } s && evidence.TryGetValue(s, out var e) ? e : null))]));
        });

    private static Task<IResult> ResolveAsync(Guid id, CaseDecisionRequest body, ICurrentUser user, HttpContext http, AdminService admin, TimeProvider clock, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (AdminCodes.Parse<CaseOutcome>(body.Outcome) is not { } outcome)
            {
                return Invalid("outcome", "outcome is content_removed, account_suspended, advertiser_contacted or other_action.");
            }

            return await admin.ResolveCaseAsync(Actor(user, http), id, outcome, body.Note, cancellationToken).ConfigureAwait(false) is { } closed
                ? TypedResults.Ok(CaseResponse.From(closed, clock.GetUtcNow()))
                : NotFound("admin.case_not_found", "Case not found.");
        });

    private static Task<IResult> DismissAsync(Guid id, CaseDecisionRequest body, ICurrentUser user, HttpContext http, AdminService admin, TimeProvider clock, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
            await admin.DismissCaseAsync(Actor(user, http), id, body.Note, cancellationToken).ConfigureAwait(false) is { } closed
                ? TypedResults.Ok(CaseResponse.From(closed, clock.GetUtcNow()))
                : NotFound("admin.case_not_found", "Case not found."));

    private static Task<IResult> GetUserAsync(
        Guid id, ICurrentUser user, HttpContext http, AdminService admin, AppealService appeals, AccountStandingService standing, ListingModerationService listings, WantedService wanted, TimeProvider clock,
        CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var summary = await standing.GetSummaryAsync(id, cancellationToken).ConfigureAwait(false);
            var (suspensions, cases) = await admin.AccountRecordAsync(Actor(user, http), id, cancellationToken).ConfigureAwait(false);
            if (!summary.HasProfile && !summary.Deleted && suspensions.Count == 0 && cases.Count == 0)
            {
                return NotFound("admin.account_not_found", "No such account.");
            }

            var listingCounts = await listings.CountByStateAsync(id, cancellationToken).ConfigureAwait(false);
            var wantedCounts = await wanted.CountByStateAsync(id, cancellationToken).ConfigureAwait(false);
            var userAppeals = await appeals.OfUserAsync(id, cancellationToken).ConfigureAwait(false);
            var now = clock.GetUtcNow();
            return TypedResults.Ok(new AdminUserResponse(
                id,
                summary.HasProfile,
                summary.Deleted,
                summary.DisplayName,
                summary.Language is { } language ? EnumText.ToText(language) : null,
                summary.CreatedAt,
                summary.DeletionScheduledFor,
                summary.SuspendedAt,
                summary.AdvertiserKind is { } advertiser ? EnumText.ToText(advertiser) : null,
                summary.HasCeaNumber,
                summary.BlockCount,
                listingCounts.ToDictionary(p => EnumText.ToText(p.Key), p => p.Value, StringComparer.Ordinal),
                wantedCounts.ToDictionary(p => EnumText.ToText(p.Key), p => p.Value, StringComparer.Ordinal),
                [.. suspensions.Select(SuspensionResponse.From)],
                [.. cases.Select(c => CaseResponse.From(c, now))],
                [.. userAppeals.Select(a => AppealSummaryResponse.From(a, now))]));
        });

    private static Task<IResult> SuspendAsync(Guid id, SuspendRequest body, ICurrentUser user, HttpContext http, AdminService admin, AccountStandingService standing, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (AdminCodes.Parse<SuspensionReason>(body.Reason) is not { } reason)
            {
                return Invalid("reason", "reason is scam, spam, harassment, discrimination, fake_listings or other.");
            }

            if (id == ProfileEndpoints.UserId(user))
            {
                return ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, "admin.self", "You cannot suspend your own account.");
            }

            // Staff accounts may have no profile; the identity provider decides whether the account exists.
            if ((await standing.GetSummaryAsync(id, cancellationToken).ConfigureAwait(false)).Deleted)
            {
                return NotFound("admin.account_not_found", "No such account, or it was deleted.");
            }

            var result = await admin.SuspendAsync(Actor(user, http), id, reason, body.Note, cancellationToken).ConfigureAwait(false);
            return result.Created ? TypedResults.Created($"/admin/v1/users/{id}", SuspensionResponse.From(result.Suspension)) : TypedResults.Ok(SuspensionResponse.From(result.Suspension));
        });

    private static Task<IResult> UnsuspendAsync(Guid id, UnsuspendRequest body, ICurrentUser user, HttpContext http, AdminService admin, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
            await admin.LiftAsync(Actor(user, http), id, body.Note, cancellationToken).ConfigureAwait(false) is { } lifted
                ? TypedResults.Ok(SuspensionResponse.From(lifted))
                : ProfileEndpoints.Problem(StatusCodes.Status409Conflict, "admin.not_suspended", "The account is not suspended."));

    private static Task<IResult> ListAuditAsync(AdminService admin, long? before, Guid? actor, string? target, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (before is <= 0 || (target is not null && !TargetPattern().IsMatch(target)))
            {
                return Invalid("before", "before is a positive sequence number; target is an ID.");
            }

            var page = await admin.ListAuditAsync(before, actor, target, cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new AuditPageResponse([.. page.Items.Select(AuditEntryResponse.From)], page.NextBefore));
        });

    private static Task<IResult> VerifyAuditAsync(ICurrentUser user, HttpContext http, AdminService admin, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            var result = await admin.VerifyAuditAsync(Actor(user, http), cancellationToken).ConfigureAwait(false);
            return TypedResults.Ok(new AuditVerificationResponse(result.Checked, result.LastSequence, result.Valid, result.FirstInvalidSequence));
        });

    private static Task<IResult> FileReportAsync(ReportSubjectKind kind, Guid id, ReportRequest body, ICurrentUser user, AdminService admin, CancellationToken cancellationToken) =>
        HandleAsync(async () =>
        {
            if (!user.EmailVerified)
            {
                return ProfileEndpoints.Problem(StatusCodes.Status403Forbidden, "report.email_unverified", "Verify your e-mail address before reporting.");
            }

            if (AdminCodes.Parse<ReportReason>(body.Reason) is not { } reason || !UserReport.ContentReasons.Contains(reason))
            {
                return Invalid("reason", "reason is scam, danger, wrong_information, already_rented, offensive, discriminatory or other.");
            }

            // The same answer whether or not this person had already reported it: repeating changes nothing.
            await admin.FileReportAsync(ProfileEndpoints.UserId(user), kind, id, reason, body.Details, cancellationToken).ConfigureAwait(false);
            return TypedResults.Accepted((string?)null);
        });

    /// <summary>Maps administration errors to problem responses (codes in API_DESIGN §16).</summary>
    public static async Task<IResult> HandleAsync(Func<Task<IResult>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (AdminDomainException ex)
        {
            var status = ex.Code switch
            {
                "report.subject_not_found" or "admin.case_not_found" or "admin.account_not_found" or "appeal.subject_not_found" => StatusCodes.Status404NotFound,
                "report.own_content" or "report.account_restricted" or "admin.own_case" or "admin.self" or "admin.target_protected"
                    or "appeal.account_restricted" or "appeal.not_permitted" or "appeal.same_decider" => StatusCodes.Status403Forbidden,
                "report.daily_limit" or "feedback.daily_limit" or "feedback.screenshot_limit" => StatusCodes.Status429TooManyRequests,
                "admin.case_closed" or "admin.not_suspended" or "admin.conflict" or "settings.changed"
                    or "appeal.already_made" or "appeal.window_closed" or "appeal.closed" => StatusCodes.Status409Conflict,
                "admin.invalid_cursor" => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status422UnprocessableEntity,
            };
            return ProfileEndpoints.Problem(status, ex.Code, ex.Message);
        }
        catch (AdminEnforcementException ex)
        {
            return ProfileEndpoints.Problem(StatusCodes.Status502BadGateway, "admin.enforcement_failed", ex.Message);
        }
    }

    public static ProblemHttpResult NotFound(string code, string message) => ProfileEndpoints.Problem(StatusCodes.Status404NotFound, code, message);

    public static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,80}$")]
    private static partial Regex TargetPattern();
}

// Request bodies refuse unknown fields (400), like the other strict APIs.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ReportRequest(string? Reason, string? Details);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CaseDecisionRequest(string? Outcome, string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SuspendRequest(string? Reason, string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record UnsuspendRequest(string? Note);

/// <summary>A moderator's decision on an ad: a reason code (sent to the advertiser) and an internal note.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ModerationDecisionRequest(string? Reason, string? Note);

internal sealed record AdminMeResponse(Guid UserId, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions);

/// <summary>Pending counts stop at <see cref="PendingLimit"/> (the portal shows "200+").</summary>
internal sealed record AdminDashboardResponse(int PendingListings, int PendingWanted, int PendingLimit, int OpenCases, int UrgentCases, int OverdueCases, int ActiveSuspensions, int OpenAppeals, int OverdueAppeals, int NewFeedback);

internal sealed record CaseResponse(
    Guid Id,
    string SubjectKind,
    Guid SubjectId,
    Guid ReportedUserId,
    string Status,
    bool Urgent,
    bool Overdue,
    DateTimeOffset OpenedAt,
    DateTimeOffset LastReportAt,
    int ReportCount,
    DateTimeOffset DueAt,
    DateTimeOffset? ClosedAt,
    Guid? ClosedBy,
    string? Outcome,
    string? Note)
{
    public static CaseResponse From(ReportCase c, DateTimeOffset now) => new(
        c.Id, AdminCodes.Of(c.SubjectKind), c.SubjectId, c.ReportedUserId, AdminCodes.Of(c.Status), c.IsUrgent, c.IsOverdue(now), c.OpenedAt, c.LastReportAt,
        c.ReportCount, c.DueAt, c.ClosedAt, c.ClosedBy, c.Outcome is { } o ? AdminCodes.Of(o) : null, c.Note);
}

internal sealed record CasePageResponse(IReadOnlyList<CaseResponse> Items, string? NextCursor);

internal sealed record ConversationEvidenceResponse(Guid ConversationId, Guid? MessageId, string? Details, string? Evidence, string? SubjectKind, Guid? SubjectId, string? TitleEn, string? TitleMy);

/// <summary>One report. <c>Evidence</c> is null for listing and request reports, and when Messaging no longer has it.</summary>
internal sealed record ReportResponse(Guid Id, Guid? ReporterId, string Reason, string? Details, DateTimeOffset CreatedAt, ConversationEvidenceResponse? Evidence)
{
    public static ReportResponse From(UserReport r, ReportRecord? source) => new(
        r.Id, r.ReporterId, AdminCodes.Of(r.Reason), r.Details, r.CreatedAt,
        source is null ? null : new ConversationEvidenceResponse(source.ConversationId, source.MessageId, source.Details, source.Evidence,
            source.SubjectKind is { } k ? EnumText.ToText(k) : null, source.SubjectId, source.TitleEn, source.TitleMy));
}

internal sealed record CaseDetailResponse(CaseResponse Case, IReadOnlyList<ReportResponse> Reports);

internal sealed record SuspensionResponse(Guid Id, Guid UserId, string Reason, string? Note, Guid SuspendedBy, DateTimeOffset SuspendedAt, Guid? LiftedBy, DateTimeOffset? LiftedAt, string? LiftNote, bool Active)
{
    public static SuspensionResponse From(Suspension s) => new(s.Id, s.UserId, AdminCodes.Of(s.Reason), s.Note, s.SuspendedBy, s.SuspendedAt, s.LiftedBy, s.LiftedAt, s.LiftNote, s.IsActive);
}

internal sealed record AdminUserResponse(
    Guid UserId,
    bool HasProfile,
    bool Deleted,
    string? DisplayName,
    string? Language,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? DeletionScheduledFor,
    DateTimeOffset? SuspendedAt,
    string? AdvertiserKind,
    bool HasCeaNumber,
    int BlockCount,
    IReadOnlyDictionary<string, int> Listings,
    IReadOnlyDictionary<string, int> WantedRequests,
    IReadOnlyList<SuspensionResponse> Suspensions,
    IReadOnlyList<CaseResponse> Cases,
    IReadOnlyList<AppealSummaryResponse> Appeals);

internal sealed record AuditEntryResponse(
    long Sequence, DateTimeOffset OccurredAt, Guid ActorId, IReadOnlyList<string> ActorRoles, string Action, string TargetKind, string TargetId, string? Reason, string? Details, string? CorrelationId, string Hash)
{
    public static AuditEntryResponse From(AuditEntry e) => new(
        e.Sequence, e.OccurredAt, e.ActorId, e.ActorRoles.Length == 0 ? [] : e.ActorRoles.Split(','), e.Action, e.TargetKind, e.TargetId, e.Reason, e.Details, e.CorrelationId, e.Hash);
}

internal sealed record AuditPageResponse(IReadOnlyList<AuditEntryResponse> Items, long? NextBefore);

internal sealed record AuditVerificationResponse(long Checked, long LastSequence, bool Valid, long? FirstInvalidSequence);
