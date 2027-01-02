using System.ComponentModel.DataAnnotations;
using ShweEain.Admin.Domain;

namespace ShweEain.Admin.Application;

/// <summary>Administration settings (configuration section <c>Admin</c>, ADR-0018).</summary>
public sealed class AdminOptions
{
    public const string SectionName = "Admin";

    /// <summary>Listing and request reports one person may file in 24 hours.</summary>
    [Range(1, 100)] public int ReportsPerDay { get; set; } = 10;

    /// <summary>Response time of a case with an urgent report: scam, danger, harassment or offensive content (D-15: 24 hours).</summary>
    [Range(1, 720)] public int UrgentResponseHours { get; set; } = 24;

    /// <summary>Response time of every other case.</summary>
    [Range(1, 720)] public int NormalResponseHours { get; set; } = 48;

    /// <summary>How long after a removal or suspension the person can appeal (ADR-0025).</summary>
    [Range(1, 365)] public int AppealDays { get; set; } = 30;

    /// <summary>Response time of an appeal.</summary>
    [Range(1, 2160)] public int AppealResponseHours { get; set; } = 168;

    /// <summary>Admin API requests per administrator per minute.</summary>
    [Range(10, 1000)] public int RequestsPerMinute { get; set; } = 120;

    /// <summary>Report submissions per member per minute (on top of <see cref="ReportsPerDay"/>).</summary>
    [Range(1, 60)] public int ReportWritesPerMinute { get; set; } = 5;

    /// <summary>Verifications of the audit chain per administrator per minute (each walks the whole log).</summary>
    [Range(1, 60)] public int AuditVerifiesPerMinute { get; set; } = 2;

    /// <summary>Pending ads counted on the dashboard (more shows as "N+").</summary>
    [Range(10, 200)] public int PendingCountLimit { get; set; } = 200;

    /// <summary>Ads listed in a moderation review queue.</summary>
    [Range(10, 200)] public int ModerationQueueLimit { get; set; } = 100;

    /// <summary>Ads that can be rejected together from a review queue (ADR-0026).</summary>
    [Range(1, 50)] public int BulkLimit { get; set; } = 20;

    /// <summary>Latest cases about an account shown on its page.</summary>
    [Range(10, 200)] public int CasesAboutLimit { get; set; } = 50;

    [Range(10, 200)] public int QueuePageSize { get; set; } = 50;

    [Range(10, 500)] public int AuditPageSize { get; set; } = 100;

    /// <summary>Entries checked per batch when the audit chain is verified.</summary>
    [Range(100, 10000)] public int AuditVerifyBatchSize { get; set; } = 1000;

    public TimeSpan UrgentResponse => TimeSpan.FromHours(UrgentResponseHours);

    public TimeSpan NormalResponse => TimeSpan.FromHours(NormalResponseHours);

    public TimeSpan AppealWindow => TimeSpan.FromDays(AppealDays);

    public TimeSpan AppealResponse => TimeSpan.FromHours(AppealResponseHours);
}

/// <summary>Who acted: the signed-in administrator (or member, for their own account actions) and the request's correlation ID.</summary>
public sealed record AdminActor(Guid Id, IReadOnlyList<string> Roles, string? CorrelationId);

/// <summary>A listing or request as the report intake needs it: whose it is and whether people can see it now.</summary>
public sealed record ReportSubject(Guid OwnerId, bool Visible);

/// <summary>Listings and requests, owned by the Listing and Wanted contexts (adapters in Core.Api).</summary>
public interface IAdminSubjects
{
    /// <summary>The listing in any state while it is stored, also when its advertiser deleted it.</summary>
    Task<ReportSubject?> FindListingAsync(Guid listingId, CancellationToken cancellationToken);

    /// <summary>The request in any state while it is stored, also when its poster deleted it.</summary>
    Task<ReportSubject?> FindRequestAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Whether the person opened the ad's contact details or started a conversation about it (K-162).</summary>
    Task<bool> HasContactedAsync(Guid userId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken);
}

/// <summary>Accounts, owned by the Profile context.</summary>
public interface IAdminMembers
{
    /// <summary>Whether the account is closing, deleted or suspended (it may not file reports).</summary>
    Task<bool> IsRestrictedAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Applies a suspension across contexts (Core.Api adapter): the profile flag, hidden listings and requests, and sign-in
/// disabled with every session ended. Lifting turns the flag and sign-in back on; hidden content stays hidden for the
/// person to put back. Both are idempotent so a failed run can be repeated.
/// </summary>
public interface IAdminAccountActions
{
    /// <summary>The account's realm roles at the identity provider, or null when there is no such account.</summary>
    Task<IReadOnlyList<string>?> RealmRolesAsync(Guid userId, CancellationToken cancellationToken);

    Task SuspendAsync(Guid userId, CancellationToken cancellationToken);

    Task LiftAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Reports with one reason code.</summary>
public sealed record ReasonReports(string Reason, int Count);

public interface IAdminRepository
{
    /// <summary>The open case about a subject and person, locked for the rest of the transaction.</summary>
    Task<ReportCase?> FindOpenCaseAsync(ReportSubjectKind kind, Guid subjectId, Guid reportedUserId, CancellationToken cancellationToken);

    Task<ReportCase?> FindCaseAsync(Guid caseId, bool lockForUpdate, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserReport>> ReportsOfCaseAsync(Guid caseId, CancellationToken cancellationToken);

    /// <summary>Whether the person already has a report in an open case about this subject.</summary>
    Task<bool> HasOpenReportAsync(Guid reporterId, ReportSubjectKind kind, Guid subjectId, CancellationToken cancellationToken);

    Task<bool> SourceReportExistsAsync(Guid sourceReportId, CancellationToken cancellationToken);

    /// <summary>Listing and request reports (not conversation reports, which Messaging limits) filed since a time.</summary>
    Task<int> CountContentReportsSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Cases in one status, ordered by priority, then the oldest first (keyset after <paramref name="after"/>).</summary>
    Task<IReadOnlyList<ReportCase>> ListCasesAsync(CaseStatus status, ReportSubjectKind? kind, CaseCursor? after, int limit, CancellationToken cancellationToken);

    /// <summary>Reports filed per day in <paramref name="timeZone"/>, and by reason, the most frequent first.</summary>
    Task<(IReadOnlyDictionary<DateOnly, int> PerDay, IReadOnlyList<ReasonReports> ByReason)> CountReportsAsync(DateTimeOffset start, DateTimeOffset until, string timeZone, CancellationToken cancellationToken);

    Task<CaseCounts> CountOpenCasesAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The most recent cases about one person, any status.</summary>
    Task<IReadOnlyList<ReportCase>> CasesAboutAsync(Guid userId, int limit, CancellationToken cancellationToken);

    Task<Suspension?> FindActiveSuspensionAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Suspension>> SuspensionsOfAsync(Guid userId, CancellationToken cancellationToken);

    Task<int> CountActiveSuspensionsAsync(CancellationToken cancellationToken);

    /// <summary>Serialises one person's reports (daily limit) or the decisions about one account.</summary>
    Task LockAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>Serialises every append to the audit log for the rest of the transaction (the chain has one head).</summary>
    Task LockAuditAsync(CancellationToken cancellationToken);

    Task<AuditEntry?> LastAuditAsync(CancellationToken cancellationToken);

    /// <summary>Newest first, before <paramref name="beforeSequence"/>, optionally for one actor or target.</summary>
    Task<IReadOnlyList<AuditEntry>> AuditPageAsync(long? beforeSequence, Guid? actorId, string? targetId, int limit, CancellationToken cancellationToken);

    /// <summary>In sequence order, after <paramref name="afterSequence"/>.</summary>
    Task<IReadOnlyList<AuditEntry>> AuditFromAsync(long afterSequence, int limit, CancellationToken cancellationToken);

    /// <summary>Account deletion: the person's reports stay, without them as the reporter.</summary>
    Task<int> ForgetReporterAsync(Guid userId, CancellationToken cancellationToken);

    void Add(ReportCase reportCase);

    void Add(UserReport report);

    void Add(Suspension suspension);

    void Add(AuditEntry entry);

    /// <summary>The newest saved ad rules; null when none were ever saved.</summary>
    Task<AdRulesVersion?> LatestAdRulesAsync(CancellationToken cancellationToken);

    void Add(AdRulesVersion rules);

    Task<AiSettingsVersion?> LatestAiSettingsAsync(CancellationToken cancellationToken);

    void Add(AiSettingsVersion settings);
}

public interface IAdminUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in one transaction and saves the tracked changes.</summary>
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

public sealed record CaseCursor(int Priority, DateTimeOffset OpenedAt, Guid Id);

public sealed record CaseCounts(int Open, int Urgent, int Overdue);

public sealed record CasePage(IReadOnlyList<ReportCase> Items, string? NextCursor);

public sealed record CaseDetail(ReportCase Case, IReadOnlyList<UserReport> Reports);

public sealed record AuditPage(IReadOnlyList<AuditEntry> Items, long? NextBefore);

/// <summary>The result of checking the whole chain: where it first breaks, if it does.</summary>
public sealed record AuditVerification(long Checked, long LastSequence, bool Valid, long? FirstInvalidSequence);

/// <summary>The suspension, and whether this call created it (false: it was active already and was applied again).</summary>
public sealed record SuspensionResult(Suspension Suspension, bool Created);

/// <summary>A conversation report from Messaging (<c>messaging.report_filed</c> v1).</summary>
public sealed record MessageReportFiled(Guid EventId, Guid ReportId, Guid ConversationId, Guid ReporterId, Guid ReportedUserId, ReportReason Reason, DateTimeOffset CreatedAt)
{
    /// <summary>The ad the conversation was about; absent in events from before ADR-0019.</summary>
    public (ReportSubjectKind Kind, Guid Id)? About { get; init; }
}

/// <summary>A suspension was recorded but applying it failed; repeat the command to apply it again.</summary>
public sealed class AdminEnforcementException : Exception
{
    public AdminEnforcementException()
    {
    }

    public AdminEnforcementException(string message)
        : base(message)
    {
    }

    public AdminEnforcementException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Audit actions (stable codes; the portal filters and shows them).</summary>
public static class AuditActions
{
    public const string ListingApproved = "listing.approved";
    public const string ListingRejected = "listing.rejected";
    public const string ListingRemoved = "listing.removed";
    public const string ListingPhotoRemoved = "listing.photo_removed";
    public const string WantedApproved = "wanted.approved";
    public const string WantedRejected = "wanted.rejected";
    public const string WantedRemoved = "wanted.removed";
    public const string CaseResolved = "case.resolved";
    public const string CaseDismissed = "case.dismissed";
    public const string CaseViewed = "case.viewed";
    public const string AccountViewed = "account.viewed";
    public const string AccountSearched = "account.searched";
    public const string DataLinkSent = "account.data_link_sent";
    public const string AccountSuspended = "account.suspended";
    public const string AccountUnsuspended = "account.unsuspended";
    public const string AppealRecorded = "appeal.recorded";
    public const string AppealAccepted = "appeal.accepted";
    public const string AppealDeclined = "appeal.declined";
    public const string AppealClosed = "appeal.closed";
    public const string FeedbackDone = "feedback.done";
    public const string FeedbackDeleted = "feedback.deleted";
    public const string AuditVerified = "audit.verified";
    public const string DeletionRequested = "account.deletion_requested";
    public const string DeletionCancelled = "account.deletion_cancelled";
    public const string SessionsRevoked = "account.sessions_revoked";
    public const string DataExported = "account.data_exported";
    public const string RecordsErased = "retention.records_erased";
    public const string StationCreated = "station.created";
    public const string StationChanged = "station.changed";
    public const string LineCreated = "transit_line.created";
    public const string LineChanged = "transit_line.changed";
    public const string AreaCreated = "area.created";
    public const string AreaChanged = "area.changed";
    public const string AmenityCreated = "amenity.created";
    public const string AmenityChanged = "amenity.changed";
    public const string AdRulesChanged = "settings.ad_rules_changed";
    public const string AiSettingsChanged = "settings.ai_changed";
}
